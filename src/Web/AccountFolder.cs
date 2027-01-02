using System.Text.Json;
using System.Text.Json.Serialization;

namespace HealthDataCollector.Web;

[JsonConverter(typeof(JsonStringEnumConverter<SourceKind>))]
internal enum SourceKind
{
    Google,
    Garmin,
}

/// <param name="SourceUserId">Kennung der Person bei Google oder Garmin, null bis zur ersten Anmeldung. Der Name in der Datei stammt aus der Zeit vor Garmin.</param>
/// <param name="PasswordHash">null, solange das Konto keinen eigenen Zugang hat.</param>
internal sealed record AccountProfile(string Name, [property: JsonPropertyName("GoogleUserId")] string? SourceUserId, string? PasswordHash = null, SourceKind Source = SourceKind.Google);

/// <summary>Alles zu einem Konto liegt in einem eigenen Ordner: Profil, Datenbank und verschlüsselte Zugangsdaten.</summary>
internal sealed class AccountFolder
{
    public const string ProfileFile = "account.json";

    /// <summary>Ersetzt das Profil eines gelöschten Kontos, dessen Ordner noch da ist.</summary>
    private const string DeletedFile = "account.deleted";
    private const int DeleteAttempts = 25;

    private readonly string _path;
    private readonly Lock _lock = new();

    private AccountFolder(string path, AccountProfile profile)
    {
        _path = path;
        Profile = profile;
    }

    public string Id => Path.GetFileName(_path);

    public AccountProfile Profile { get; private set; }

    public string DirectoryPath => _path;

    public string ProfilePath => Path.Combine(_path, ProfileFile);

    public string DatabasePath => Path.Combine(_path, "health.db");

    public string TokenPath => Path.Combine(_path, "google-token.bin");

    public string ApiKeyPath => Path.Combine(_path, "garmin-key.bin");

    public static IReadOnlyList<AccountFolder> ReadAll(string root) =>
    [
        .. from path in Directory.EnumerateDirectories(root)
           let file = Path.Combine(path, ProfileFile)
           where File.Exists(file)
           let profile = JsonSerializer.Deserialize<AccountProfile>(File.ReadAllBytes(file))
           where profile is not null
           orderby profile.Name
           select new AccountFolder(path, profile),
    ];

    /// <summary>Räumt Ordner weg, bei denen das Löschen nicht zu Ende kam.</summary>
    public static void DeleteLeftovers(string root)
    {
        foreach (var path in Directory.EnumerateDirectories(root).Where(p => File.Exists(Path.Combine(p, DeletedFile))))
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Ein anderes Programm hält eine Datei offen. Der nächste Start versucht es wieder.
            }
        }
    }

    public static AccountFolder Create(string root, string id, string name, SourceKind source)
    {
        var path = Path.Combine(root, id);
        PrivateDirectory.Ensure(path);
        var folder = new AccountFolder(path, new AccountProfile(name, SourceUserId: null, Source: source));
        folder.Update(profile => profile);
        return folder;
    }

    public void Update(Func<AccountProfile, AccountProfile> change)
    {
        lock (_lock)
        {
            var profile = change(Profile);
            File.WriteAllBytes(ProfilePath + ".tmp", JsonSerializer.SerializeToUtf8Bytes(profile));
            File.Move(ProfilePath + ".tmp", ProfilePath, overwrite: true);
            Profile = profile;
        }
    }

    public void MarkDeleted()
    {
        lock (_lock)
        {
            File.Move(ProfilePath, Path.Combine(_path, DeletedFile), overwrite: true);
        }
    }

    /// <summary>Löscht den Ordner. Eine Abfrage, die gerade noch läuft, hält die Datenbank unter Windows kurz gesperrt.</summary>
    /// <param name="releaseFiles">Gibt vorgehaltene Dateien frei, vor jedem Versuch.</param>
    public async Task DeleteAsync(Action releaseFiles)
    {
        for (var attempt = 1; ; attempt++)
        {
            releaseFiles();
            try
            {
                // Die Markierung verschwindet zuletzt, sonst bliebe nach einem Abbruch ein Ordner ohne Hinweis stehen.
                foreach (var file in Directory.EnumerateFiles(_path).Where(f => Path.GetFileName(f) != DeletedFile))
                {
                    File.Delete(file);
                }

                Directory.Delete(_path, recursive: true);
                return;
            }
            catch (Exception exception) when (attempt < DeleteAttempts && exception is IOException or UnauthorizedAccessException)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200));
            }
        }
    }
}
