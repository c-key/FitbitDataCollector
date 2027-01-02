namespace HealthDataCollector.Web;

public sealed class BackupOptions
{
    /// <summary>Hier bekommt jedes Konto einen Unterordner mit seinen Sicherungen. Leer heißt: keine Sicherung.</summary>
    public string Directory { get; set; } = "";

    public int IntervalDays { get; set; } = 7;

    /// <summary>So viele Sicherungen bleiben je Konto liegen, ältere löscht der Collector.</summary>
    public int Keep { get; set; } = 4;
}

public sealed class CollectorOptions
{
    /// <summary>Leer heißt: %LOCALAPPDATA%\HealthDataCollector, unter Linux ~/.local/share/HealthDataCollector.</summary>
    public string DataDirectory { get; set; } = "";

    /// <summary>Schlüssel für die verschlüsselten Google-Tokens und Garmin-Schlüssel. Leer heißt: Unterordner „keys“ im Datenordner.</summary>
    public string KeysDirectory { get; set; } = "";

    /// <summary>Ältester Tag, der nachgeladen wird. Leer heißt: drei Jahre zurück.</summary>
    public DateOnly? HistoryStart { get; set; }

    public int SyncIntervalMinutes { get; set; } = 60;

    public int LateDataDays { get; set; } = 7;

    /// <summary>Passwort des Verwalters. Pflicht, sobald die Anwendung nicht nur über localhost erreichbar ist.</summary>
    public string Password { get; set; } = "";

    /// <summary>Zeigt erfundene Konten aus einem eigenen Ordner und spricht nicht mit Google.</summary>
    public bool Demo { get; set; }

    public BackupOptions Backup { get; set; } = new();

    public ThemeOptions Theme { get; set; } = new();

    /// <summary>Warnungen und Grenzen je Messreihe für die Diagramme. Jedes Konto kann eigene speichern.</summary>
    public IDictionary<string, LimitOptions?> Limits { get; } = new Dictionary<string, LimitOptions?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Der Puls, ab dem jede Zone beginnt, aufsteigend. Leer heißt: keine Zonen. Jedes Konto kann eigene speichern.</summary>
    public IList<double> HeartRateZones { get; } = [];

    public string ResolvedDataDirectory => DataDirectory.Length > 0
        ? Path.GetFullPath(DataDirectory)
        : Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.Create),
            "HealthDataCollector");

    /// <summary>Je Konto ein Unterordner. Erfundene Daten liegen nie neben echten.</summary>
    public string AccountsDirectory => Path.Combine(ResolvedDataDirectory, Demo ? "demo" : "accounts");

    public string ResolvedKeysDirectory => KeysDirectory.Length > 0
        ? Path.GetFullPath(KeysDirectory)
        : Path.Combine(ResolvedDataDirectory, "keys");

    public void Validate()
    {
        if (SyncIntervalMinutes < 5)
        {
            throw new InvalidOperationException("Collector:SyncIntervalMinutes muss mindestens 5 sein.");
        }

        if (LateDataDays is < 0 or > 30)
        {
            throw new InvalidOperationException("Collector:LateDataDays muss zwischen 0 und 30 liegen.");
        }

        if (Backup.IntervalDays is < 1 or > 365 || Backup.Keep is < 1 or > 100)
        {
            throw new InvalidOperationException("Collector:Backup:IntervalDays muss zwischen 1 und 365 liegen, Collector:Backup:Keep zwischen 1 und 100.");
        }

        if (Backup.Directory.Length > 0 && Contains(ResolvedDataDirectory, Path.GetFullPath(Backup.Directory)))
        {
            // Sonst hielte der nächste Start eine Sicherung für ein Konto, oder das Löschen eines Kontos träfe sie mit.
            throw new InvalidOperationException("Collector:Backup:Directory darf nicht im Datenordner liegen.");
        }

        if (Password.Length is > 0 and < AccountAccess.MinPasswordLength)
        {
            throw new InvalidOperationException($"Collector:Password braucht mindestens {AccountAccess.MinPasswordLength} Zeichen.");
        }
    }

    private static bool Contains(string directory, string path)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }
}
