using HealthDataCollector.Sqlite;
using ICSharpCode.SharpZipLib.Zip;

namespace HealthDataCollector.Web;

/// <summary>
/// Stellt die Kopie einer Datenbank zum Herunterladen bereit, auf Wunsch als ZIP mit Passwort.
/// Zwischendateien liegen im Kontoordner, weil nur das eigene Benutzerkonto ihn lesen darf.
/// </summary>
internal sealed class DatabaseExport(SqliteHealthExport export, string folder, string source)
{
    private const string Prefix = "export-";

    private readonly Lock _lock = new();

    /// <param name="password">null für eine unverschlüsselte Datei.</param>
    /// <returns>Die Datei verschwindet, sobald der Aufrufer sie schließt.</returns>
    public Stream Create(string? password)
    {
        lock (_lock)
        {
            DeleteLeftovers();
            var database = NewPath();
            try
            {
                export.Write(database, source);
                if (password is null)
                {
                    return OpenOnce(database);
                }

                var archive = NewPath();
                try
                {
                    Encrypt(database, archive, password);
                    return OpenOnce(archive);
                }
                catch
                {
                    File.Delete(archive);
                    throw;
                }
                finally
                {
                    File.Delete(database);
                }
            }
            catch
            {
                File.Delete(database);
                throw;
            }
        }
    }

    /// <summary>Gibt einen freien Pfad im Kontoordner und löscht die Datei danach.</summary>
    public T WithTemporaryFile<T>(Func<string, T> action)
    {
        lock (_lock)
        {
            DeleteLeftovers();
            var path = NewPath();
            try
            {
                return action(path);
            }
            finally
            {
                File.Delete(path);
            }
        }
    }

    private static void Encrypt(string database, string archive, string password)
    {
        using var zip = new ZipOutputStream(File.Create(archive)) { Password = password };
        zip.PutNextEntry(new ZipEntry("health.db") { AESKeySize = 256 });
        using var input = File.OpenRead(database);
        input.CopyTo(zip);
        zip.CloseEntry();
    }

    private static FileStream OpenOnce(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81_920, FileOptions.DeleteOnClose | FileOptions.Asynchronous);

    private string NewPath() => Path.Combine(folder, $"{Prefix}{Guid.NewGuid():N}.tmp");

    /// <summary>Nach einem Absturz bliebe sonst eine unverschlüsselte Kopie liegen.</summary>
    private void DeleteLeftovers()
    {
        foreach (var path in Directory.EnumerateFiles(folder, $"{Prefix}*"))
        {
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // Windows sperrt Dateien, die gerade jemand herunterlädt. Die verschwinden danach von selbst.
            }
        }
    }
}
