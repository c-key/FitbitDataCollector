using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Http;

public interface IAccessTokens
{
    /// <param name="rejectedToken">Token, das die API gerade mit 401 abgelehnt hat.</param>
    Task<string> GetAsync(string? rejectedToken, CancellationToken cancellationToken);
}

/// <summary>Anfragen an eine Gesundheits-API mit Token, Wiederholung und einheitlichen Fehlern.</summary>
/// <param name="errorPath">Wo die API in einer Fehlerantwort die Begründung nennt.</param>
public sealed class HealthApiClient(HttpClient http, IAccessTokens tokens, TimeProvider time, string errorPath)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(2);

    /// <param name="accepted">Fehlercode, den der Aufrufer selbst auswertet.</param>
    public async Task<HttpResponseMessage> SendAsync(
        Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken, HttpStatusCode? accepted = null)
    {
        ArgumentNullException.ThrowIfNull(createRequest);
        string? rejectedToken = null;
        for (var attempt = 1; ; attempt++)
        {
            var accessToken = await tokens.GetAsync(rejectedToken, cancellationToken);
            using var request = createRequest();
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (response.IsSuccessStatusCode || response.StatusCode == accepted)
            {
                return response;
            }

            using (response)
            {
                if (response.StatusCode == HttpStatusCode.Unauthorized && rejectedToken is null)
                {
                    rejectedToken = accessToken;
                    continue;
                }

                var retryable = response.StatusCode == HttpStatusCode.TooManyRequests || (int)response.StatusCode >= 500;
                if (!retryable || attempt >= MaxAttempts)
                {
                    throw new HealthSourceException(await DescribeErrorAsync(response, cancellationToken));
                }

                await Task.Delay(RetryDelay(response, attempt), time, cancellationToken);
            }
        }
    }

    public static async Task<JsonDocument> ReadJsonAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(response);
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new HealthSourceException("Die Antwort ist kein gültiges JSON.", exception);
        }
    }

    private TimeSpan RetryDelay(HttpResponseMessage response, int attempt)
    {
        var requested = response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - time.GetUtcNow(),
            _ => TimeSpan.FromSeconds(Math.Pow(2, attempt)),
        };
        return TimeSpan.FromTicks(Math.Clamp(requested.Ticks, TimeSpan.TicksPerSecond, MaxRetryDelay.Ticks));
    }

    private async Task<string> DescribeErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var message = "";
        try
        {
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
            message = JsonValues.Text(json.RootElement, errorPath) ?? "";
        }
        catch (JsonException)
        {
            // Proxys antworten mit HTML, dann reicht der Statuscode.
        }

        return $"HTTP {(int)response.StatusCode} {(message.Length > 300 ? message[..300] : message)}".TrimEnd();
    }
}
