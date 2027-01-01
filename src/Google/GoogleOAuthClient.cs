using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Google;

/// <summary>OAuth 2.0 Authorization Code Flow mit PKCE, nur mit Leserechten.</summary>
public sealed class GoogleOAuthClient(HttpClient http, GoogleOptions options, TimeProvider time)
{
    private static readonly Uri TokenEndpoint = new("https://oauth2.googleapis.com/token");
    private static readonly Uri RevokeEndpoint = new("https://oauth2.googleapis.com/revoke");

    public static string CreateRandomValue() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public Uri BuildAuthorizationUri(string redirectUri, string state, string codeVerifier)
    {
        var challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier)));
        var query = new Dictionary<string, string>
        {
            ["client_id"] = options.ClientId,
            ["redirect_uri"] = redirectUri,
            ["response_type"] = "code",
            ["scope"] = string.Join(' ', GoogleDataTypeCatalog.RequiredScopes.Where(s => !options.IsExcluded(s))),
            ["state"] = state,
            ["code_challenge"] = challenge,
            ["code_challenge_method"] = "S256",
            ["access_type"] = "offline",
            // select_account: Jedes Konto im Collector gehört zu einem anderen Google-Konto.
            // consent: Ohne erneute Zustimmung liefert Google beim zweiten Mal kein Refresh-Token mehr.
            ["prompt"] = "select_account consent",
        };
        return new Uri("https://accounts.google.com/o/oauth2/v2/auth?"
            + string.Join('&', query.Select(p => $"{p.Key}={Uri.EscapeDataString(p.Value)}")));
    }

    public Task<OAuthToken> ExchangeCodeAsync(
        string code, string redirectUri, string codeVerifier, CancellationToken cancellationToken) =>
        RequestTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["code_verifier"] = codeVerifier,
            },
            previous: null,
            cancellationToken);

    public Task<OAuthToken> RefreshAsync(OAuthToken token, CancellationToken cancellationToken) =>
        RequestTokenAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = token.RefreshToken,
            },
            token,
            cancellationToken);

    /// <returns>false, wenn Google den Widerruf nicht bestätigt hat.</returns>
    public async Task<bool> RevokeAsync(OAuthToken token, CancellationToken cancellationToken)
    {
        using var content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token.RefreshToken });
        try
        {
            using var response = await http.PostAsync(RevokeEndpoint, content, cancellationToken);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
    }

    private async Task<OAuthToken> RequestTokenAsync(
        Dictionary<string, string> form, OAuthToken? previous, CancellationToken cancellationToken)
    {
        form["client_id"] = options.ClientId;
        form["client_secret"] = options.ClientSecret;
        using var content = new FormUrlEncodedContent(form);
        using var response = await http.PostAsync(TokenEndpoint, content, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            var error = ReadError(body);
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized && error == "invalid_grant")
            {
                throw new ReauthorizationRequiredException("Google hat die Anmeldung abgelehnt oder sie ist abgelaufen.");
            }

            RetryAfter.ThrowIfLimited(response, time);
            throw new HealthSourceException($"Token-Anfrage: HTTP {(int)response.StatusCode} {error}");
        }

        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        var refreshToken = Text(root, "refresh_token") ?? previous?.RefreshToken;
        if (Text(root, "access_token") is not { } accessToken || refreshToken is null)
        {
            throw new HealthSourceException("Google hat kein vollständiges Token geliefert.");
        }

        return new OAuthToken(
            accessToken,
            refreshToken,
            time.GetUtcNow().AddSeconds(Number(root, "expires_in") ?? 0),
            Text(root, "scope")?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? previous?.Scopes ?? []);
    }

    private static string ReadError(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return Text(json.RootElement, "error") ?? "unbekannter Fehler";
        }
        catch (JsonException)
        {
            return "unbekannter Fehler";
        }
    }

    private static string Base64Url(byte[] bytes) => System.Buffers.Text.Base64Url.EncodeToString(bytes);
}
