using System.Net.Http.Headers;
using System.Text.Json;
using HealthDataCollector.Core.Ports;
using static HealthDataCollector.Google.JsonValues;

namespace HealthDataCollector.Google;

/// <summary>Liest die feste Nutzerkennung, damit Daten verschiedener Personen nicht in einer Datenbank landen.</summary>
public sealed class GoogleIdentityClient(HttpClient http)
{
    private static readonly Uri IdentityEndpoint = new("https://health.googleapis.com/v4/users/me/identity");

    /// <exception cref="HealthSourceException">Google liefert keine Kennung, z. B. weil keine Berechtigung erteilt wurde.</exception>
    public async Task<string> GetUserIdAsync(OAuthToken token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);
        using var request = new HttpRequestMessage(HttpMethod.Get, IdentityEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            throw new HealthSourceException($"Nutzerkennung: HTTP {(int)response.StatusCode}");
        }

        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            return Text(json.RootElement, "healthUserId") ?? throw new HealthSourceException("Google hat keine Nutzerkennung geliefert.");
        }
        catch (JsonException exception)
        {
            throw new HealthSourceException("Die Antwort zur Nutzerkennung ist kein gültiges JSON.", exception);
        }
    }
}
