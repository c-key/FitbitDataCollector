using System.Text.Json;

namespace FitbitDataCollector.Web;

/// <param name="GoogleUserId">Kennung des Google-Kontos, null bis zur ersten Anmeldung.</param>
internal sealed record AccountProfile(string Name, string? GoogleUserId);

/// <summary>Alles zu einem Konto liegt in einem eigenen Ordner: Profil, Datenbank und verschlüsseltes Google-Token.</summary>
internal sealed class AccountFolder
{
    private const string ProfileFile = "account.json";

    private readonly string _path;

    private AccountFolder(string path, AccountProfile profile)
    {
        _path = path;
        Profile = profile;
    }

    public string Id => Path.GetFileName(_path);

    public AccountProfile Profile { get; private set; }

    public string DatabasePath => Path.Combine(_path, "health.db");

    public string TokenPath => Path.Combine(_path, "google-token.bin");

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

    public static AccountFolder Create(string root, string id, string name)
    {
        var path = Path.Combine(root, id);
        PrivateDirectory.Ensure(path);
        var folder = new AccountFolder(path, new AccountProfile(name, GoogleUserId: null));
        folder.Save(folder.Profile);
        return folder;
    }

    public void Save(AccountProfile profile)
    {
        var file = Path.Combine(_path, ProfileFile);
        File.WriteAllBytes(file + ".tmp", JsonSerializer.SerializeToUtf8Bytes(profile));
        File.Move(file + ".tmp", file, overwrite: true);
        Profile = profile;
    }
}
