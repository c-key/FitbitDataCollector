using System.Globalization;
using HealthDataCollector.Sqlite;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Web;

internal sealed record BackupCopy(DateOnly Day, long Bytes);

/// <summary>
/// Sicherungen eines Kontos in einem eigenen Ordner: Kopien der Datenbank und das Profil.
/// Zugangsdaten fehlen absichtlich, nach dem Wiederherstellen verbindet man das Konto neu.
/// Je Tag gibt es eine Datei. Sonst verdrängten mehrere Sicherungen von Hand an einem Tag alle älteren.
/// </summary>
internal sealed class AccountBackup(BackupOptions options, AccountFolder folder, DatabaseMaintenance maintenance, TimeProvider time)
{
    private const string Prefix = "health-";
    private const string Suffix = ".db";
    private const string DayFormat = "yyyy-MM-dd";

    private readonly Lock _lock = new();

    public bool IsEnabled => options.Directory.Length > 0;

    public int IntervalDays => options.IntervalDays;

    public int Keep => options.Keep;

    public string DirectoryPath => Path.Combine(Path.GetFullPath(options.Directory), folder.Id);

    /// <summary>Warum die letzte Sicherung seit dem Start gescheitert ist, null nach einer gelungenen.</summary>
    public string? LastError { get; private set; }

    /// <returns>Neueste zuerst. Leer auch dann, wenn der Ordner gerade nicht erreichbar ist.</returns>
    public IReadOnlyList<BackupCopy> GetCopies() => [.. FindFiles().Select(f => new BackupCopy(f.Day, f.File.Length))];

    /// <summary>Sichert, wenn die neueste Kopie alt genug ist. Eine leere Datenbank verdrängt keine ältere Sicherung.</summary>
    /// <returns>false, wenn nichts zu tun war.</returns>
    public bool CreateIfDue()
    {
        if (!IsEnabled || (FindFiles().FirstOrDefault() is { } newest && newest.Day.AddDays(IntervalDays) > Today()) || !maintenance.HasData())
        {
            return false;
        }

        Create();
        return true;
    }

    /// <exception cref="BackupException">Mit einem Grund, den die Oberfläche zeigen kann.</exception>
    public void Create()
    {
        lock (_lock)
        {
            try
            {
                Write();
                LastError = null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SqliteException or InvalidDataException)
            {
                LastError = exception.Message;
                throw new BackupException(exception.Message, exception);
            }
        }
    }

    public void DeleteAll()
    {
        lock (_lock)
        {
            if (!IsEnabled || !Directory.Exists(DirectoryPath))
            {
                return;
            }

            foreach (var (_, file) in FindFiles())
            {
                file.Delete();
            }

            File.Delete(Path.Combine(DirectoryPath, AccountFolder.ProfileFile));
            if (!Directory.EnumerateFileSystemEntries(DirectoryPath).Any())
            {
                Directory.Delete(DirectoryPath);
            }
        }
    }

    private void Write()
    {
        PrivateDirectory.Ensure(DirectoryPath);
        var target = Path.Combine(DirectoryPath, $"{Prefix}{Today().ToString(DayFormat, CultureInfo.InvariantCulture)}{Suffix}");
        var temporary = target + ".tmp";
        try
        {
            File.Delete(temporary);
            if (DiskSpace.Free(DirectoryPath) < new FileInfo(folder.DatabasePath).Length)
            {
                throw new IOException("Im Ordner für Sicherungen ist zu wenig Platz frei.");
            }

            maintenance.CopyTo(temporary);
            // Erst die fertige Datei bekommt ihren Namen. Nach einem Abbruch bleibt so keine halbe Sicherung stehen.
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }

        File.Copy(folder.ProfilePath, Path.Combine(DirectoryPath, AccountFolder.ProfileFile), overwrite: true);
        foreach (var (_, file) in FindFiles().Skip(Keep))
        {
            file.Delete();
        }
    }

    /// <summary>Nur Dateien mit genau diesem Namensmuster, andere im Ordner gehören nicht dem Collector.</summary>
    private List<BackupFile> FindFiles()
    {
        if (!IsEnabled || !Directory.Exists(DirectoryPath))
        {
            return [];
        }

        return
        [
            .. from file in new DirectoryInfo(DirectoryPath).EnumerateFiles($"{Prefix}*{Suffix}")
               let day = ParseDay(file.Name)
               where day is not null
               orderby day descending
               select new BackupFile(day.Value, file),
        ];
    }

    private static DateOnly? ParseDay(string name) =>
        name.Length == Prefix.Length + DayFormat.Length + Suffix.Length
        && DateOnly.TryParseExact(name.AsSpan(Prefix.Length, DayFormat.Length), DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    private DateOnly Today() => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    private sealed record BackupFile(DateOnly Day, FileInfo File);
}

internal sealed class BackupException(string message, Exception inner) : Exception(message, inner);
