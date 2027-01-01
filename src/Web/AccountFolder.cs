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
    private const string ProfileFile = "account.json";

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
            var file = Path.Combine(_path, ProfileFile);
            File.WriteAllBytes(file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(profile));
            File.Move(file + ".tmp", file, overwrite: true);
            Profile = profile;
        }
    }
}
