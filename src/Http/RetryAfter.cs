using System.Net;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Http;

/// <summary>Wie lange die API keine weitere Anfrage sehen will.</summary>
public static class RetryAfter
{
    /// <summary>Kürzer pausiert ein Konto nach einem Limit nie, auch wenn die API keine Dauer nennt.</summary>
    private static readonly TimeSpan MinPause = TimeSpan.FromMinutes(15);

    public static TimeSpan? Read(HttpResponseMessage response, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(time);
        return response.Headers.RetryAfter switch
        {
            { Delta: { } delta } => delta,
            { Date: { } date } => date - time.GetUtcNow(),
            _ => null,
        };
    }

    public static RetryLaterException CreateException(HttpResponseMessage response, TimeProvider time)
    {
        var requested = Read(response, time) ?? TimeSpan.Zero;
        return new RetryLaterException(
            $"HTTP {(int)response.StatusCode}", time.GetUtcNow() + (requested > MinPause ? requested : MinPause));
    }

    /// <summary>Für Anfragen nach einem Token, die niemand wiederholt.</summary>
    public static void ThrowIfLimited(HttpResponseMessage response, TimeProvider time)
    {
        ArgumentNullException.ThrowIfNull(response);
        if (response.StatusCode == HttpStatusCode.TooManyRequests
            || (response.StatusCode == HttpStatusCode.ServiceUnavailable && response.Headers.RetryAfter is not null))
        {
            throw CreateException(response, time);
        }
    }
}
