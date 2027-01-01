using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace HealthDataCollector.Web;

/// <summary>
/// Entscheidet, wer welches Konto sieht. Der Verwalter meldet sich nur mit <see cref="CollectorOptions.Password"/> an
/// und sieht alle Konten, ein Kontozugang sieht nur das eigene. Ohne Passwort in den Einstellungen
/// gibt es keine Anmeldung, dann ist jeder am Rechner Verwalter.
/// </summary>
internal sealed class AccountAccess(CollectorOptions options, AccountRegistry accounts)
{
    public const int MinPasswordLength = 12;

    private const int MaxPasswordLength = 200;
    private const string AdminRole = "admin";
    private const string AccountClaim = "account";
    private const string StampClaim = "stamp";

    private static readonly PasswordHasher<AccountProfile> Hasher = new();
    private static readonly AccountProfile Nobody = new("", null);

    /// <summary>Damit ein unbekannter Name genauso lange rechnet wie ein falsches Passwort.</summary>
    private static readonly string UnusedHash = Hasher.HashPassword(Nobody, RandomNumberGenerator.GetHexString(32));

    public static bool IsAcceptable(string? password) => password?.Length is >= MinPasswordLength and <= MaxPasswordLength;

    public static string Hash(string password) => Hasher.HashPassword(Nobody, password);

    public bool IsAdmin(ClaimsPrincipal user) => options.Password.Length == 0 || user.IsInRole(AdminRole);

    public IEnumerable<Account> Visible(ClaimsPrincipal user) => accounts.All.Where(a => MaySee(user, a));

    /// <returns>null bei unbekannten und bei fremden Konten, damit sich beides von außen nicht unterscheidet.</returns>
    public Account? Find(ClaimsPrincipal user, string? id) =>
        accounts.Find(id) is { } account && MaySee(user, account) ? account : null;

    /// <param name="name">Name des Kontos, leer für den Verwalter.</param>
    /// <returns>null, wenn Name oder Passwort nicht stimmen.</returns>
    public ClaimsPrincipal? Authenticate(string? name, string? password)
    {
        if (options.Password.Length == 0)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Equal(password ?? "", options.Password) ? CreateAdmin() : null;
        }

        var account = accounts.All.FirstOrDefault(a => string.Equals(a.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));
        var hash = account?.PasswordHash;
        var matches = Hasher.VerifyHashedPassword(Nobody, hash ?? UnusedHash, password ?? "") != PasswordVerificationResult.Failed;
        return matches && account is not null && hash is not null ? CreateUser(account.Id, hash) : null;
    }

    /// <summary>Neue Sitzung nach einer Passwortänderung, die alte gilt dann nicht mehr.</summary>
    public static ClaimsPrincipal CreateUser(string accountId, string passwordHash) =>
        Create(new Claim(AccountClaim, accountId), new Claim(StampClaim, Stamp(passwordHash)));

    /// <summary>Eine Sitzung endet, sobald sich das Passwort ändert, mit dem sie begonnen hat.</summary>
    public bool IsCurrent(ClaimsPrincipal user)
    {
        var secret = user.IsInRole(AdminRole)
            ? options.Password
            : accounts.Find(user.FindFirstValue(AccountClaim))?.PasswordHash;
        return !string.IsNullOrEmpty(secret) && Equal(user.FindFirstValue(StampClaim) ?? "", Stamp(secret));
    }

    private bool MaySee(ClaimsPrincipal user, Account account) =>
        IsAdmin(user) || user.FindFirstValue(AccountClaim) == account.Id;

    private ClaimsPrincipal CreateAdmin() =>
        Create(new Claim(ClaimTypes.Role, AdminRole), new Claim(StampClaim, Stamp(options.Password)));

    private static ClaimsPrincipal Create(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

    private static string Stamp(string secret) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));

    private static bool Equal(string given, string expected) => CryptographicOperations.FixedTimeEquals(
        SHA256.HashData(Encoding.UTF8.GetBytes(given)), SHA256.HashData(Encoding.UTF8.GetBytes(expected)));
}
