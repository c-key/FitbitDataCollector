using System.Security.Cryptography;
using System.Text;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;
using Microsoft.AspNetCore.DataProtection;

namespace HealthDataCollector.Web;

/// <summary>Verbindet ein Konto mit Google und trennt es wieder.</summary>
internal static partial class GoogleEndpoints
{
    private const string StateCookie = "fdc-oauth";
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    public static void MapGoogle(this IEndpointRouteBuilder app)
    {
        app.MapGet("/auth/login", Login);
        // Anonym, weil der state-Cookie beweist, dass ein angemeldeter Nutzer den Vorgang gestartet hat.
        app.MapGet("/auth/callback", CallbackAsync).AllowAnonymous();
        app.MapPost("/api/accounts/{accountId}/disconnect", async (Account account, CancellationToken cancellationToken) =>
            Results.Ok(new { revoked = await account.Connection.DisconnectAsync(cancellationToken) }));
    }

    private static IResult Login(
        HttpContext context,
        string account,
        AccountAccess access,
        CollectorOptions collector,
        GoogleOptions options,
        GoogleOAuthClient oauth,
        IDataProtectionProvider protection)
    {
        if (access.Find(context.User, account) is not { Kind: SourceKind.Google } found)
        {
            return Results.NotFound();
        }

        if (collector.Demo || !options.IsConfigured)
        {
            return Results.Redirect("/?error=config");
        }

        var state = GoogleOAuthClient.CreateRandomValue();
        var verifier = GoogleOAuthClient.CreateRandomValue();
        context.Response.Cookies.Append(
            StateCookie,
            Protector(protection).Protect($"{state}.{verifier}.{found.Id}", StateLifetime),
            new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                MaxAge = StateLifetime,
                Path = "/auth",
                SameSite = SameSiteMode.Lax,
                Secure = context.Request.IsHttps,
            });
        return Results.Redirect(oauth.BuildAuthorizationUri(RedirectUri(context), state, verifier).AbsoluteUri);
    }

    private static async Task<IResult> CallbackAsync(
        HttpContext context,
        string? code,
        string? state,
        GoogleOAuthClient oauth,
        GoogleIdentityClient identity,
        AccountRegistry accounts,
        IDataProtectionProvider protection,
        ILogger<GoogleOAuthClient> logger,
        CancellationToken cancellationToken)
    {
        var cookie = context.Request.Cookies[StateCookie];
        context.Response.Cookies.Delete(StateCookie, new CookieOptions { Path = "/auth" });
        if (ReadState(cookie, state, protection) is not var (verifier, accountId) || accounts.Find(accountId) is not { Connection: AccessTokenProvider tokens } account)
        {
            return Results.Redirect("/?error=state");
        }

        if (string.IsNullOrEmpty(code))
        {
            return Results.Redirect("/?error=denied");
        }

        try
        {
            var token = await oauth.ExchangeCodeAsync(code, RedirectUri(context), verifier, cancellationToken);
            var userId = await identity.GetUserIdAsync(token, cancellationToken);

            // Das neue Token hier nicht widerrufen: Google würde damit auch das richtige Konto dieser Person trennen.
            if (account.SourceUserId is { } known && known != userId)
            {
                return Results.Redirect("/?error=mismatch");
            }

            if (accounts.IsTaken(account, userId))
            {
                return Results.Redirect("/?error=duplicate");
            }

            account.Connect(userId, () => tokens.Accept(token));
        }
        catch (Exception exception) when (ConnectFailure.Describe(exception, cancellationToken) is { } reason)
        {
            LogConnectFailure(logger, account.Id, reason);
            return Results.Redirect("/?error=token");
        }

        return Results.Redirect($"/?account={account.Id}&connected=1");
    }

    private static (string Verifier, string AccountId)? ReadState(string? cookie, string? state, IDataProtectionProvider protection)
    {
        if (string.IsNullOrEmpty(cookie) || string.IsNullOrEmpty(state))
        {
            return null;
        }

        try
        {
            var parts = Protector(protection).Unprotect(cookie).Split('.');
            return CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(parts[0]), Encoding.UTF8.GetBytes(state))
                ? (parts[1], parts[2])
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static ITimeLimitedDataProtector Protector(IDataProtectionProvider protection) =>
        protection.CreateProtector("oauth-state-v1").ToTimeLimitedDataProtector();

    [LoggerMessage(LogLevel.Warning, "Konto {Account}: Verbinden mit Google gescheitert ({Reason})")]
    private static partial void LogConnectFailure(ILogger logger, string account, string reason);

    private static string RedirectUri(HttpContext context) =>
        $"{context.Request.Scheme}://{context.Request.Host}/auth/callback";
}
