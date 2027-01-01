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
/// <param name="minInterval">Mindestabstand zwischen zwei Anfragen.</param>
public sealed class HealthApiClient(
    HttpClient http, IAccessTokens tokens, TimeProvider time, string errorPath, TimeSpan minInterval = default)
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan MinRetryDelay = TimeSpan.FromSeconds(1);

    /// <summary>Verlangt die API eine längere Pause, endet der Lauf, statt so lange zu warten.</summary>
    private static readonly TimeSpan MaxRetryDelay = TimeSpan.FromMinutes(2);

    private long? _lastRequest;

    /// <param name="accepted">Fehlercode, den der Aufrufer selbst auswertet.</param>
    /// <exception cref="RetryLaterException">Die API drosselt das Konto.</exception>
    public async Task<HttpResponseMessage> SendAsync(
        Func<HttpRequestMessage> createRequest, CancellationToken cancellationToken, HttpStatusCode? accepted = null)
    {
        ArgumentNullException.ThrowIfNull(createRequest);
        string? rejectedToken = null;
        for (var attempt = 1; ; attempt++)
        {
            var accessToken = await tokens.GetAsync(rejectedToken, cancellationToken);
            await KeepIntervalAsync(cancellationToken);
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

                var limited = response.StatusCode == HttpStatusCode.TooManyRequests;
                var retryable = limited || (int)response.StatusCode >= 500;
                var requested = RetryAfter.Read(response, time);
                if (retryable && (requested > MaxRetryDelay || (limited && attempt >= MaxAttempts)))
                {
                    throw RetryAfter.CreateException(response, time);
                }

                if (!retryable || attempt >= MaxAttempts)
                {
                    throw new HealthSourceException(await DescribeErrorAsync(response, cancellationToken));
                }

                var delay = requested ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                await Task.Delay(delay < MinRetryDelay ? MinRetryDelay : delay, time, cancellationToken);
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

    private async Task KeepIntervalAsync(CancellationToken cancellationToken)
    {
        if (_lastRequest is { } last && minInterval - time.GetElapsedTime(last) is { Ticks: > 0 } remaining)
        {
            await Task.Delay(remaining, time, cancellationToken);
        }

        _lastRequest = time.GetTimestamp();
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
