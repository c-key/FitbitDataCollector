using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Web;

/// <summary>Grund einer gescheiterten Anmeldung für Oberfläche und Protokoll, ohne Schlüssel, Token und Antwortinhalt.</summary>
internal static class ConnectFailure
{
    /// <returns>null, wenn der Fehler nicht von der Quelle kommt.</returns>
    public static string? Describe(Exception exception, CancellationToken cancellationToken) => exception switch
    {
        HttpRequestException { StatusCode: { } status } => $"HTTP {(int)status}",
        HttpRequestException failure => $"keine Verbindung ({failure.HttpRequestError})",
        OperationCanceledException when !cancellationToken.IsCancellationRequested => "keine Antwort innerhalb der Wartezeit",
        HealthSourceException or RetryLaterException or ReauthorizationRequiredException => exception.Message,
        _ => null,
    };
}
