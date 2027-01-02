using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>Woher die Gesundheitsdaten kommen.</summary>
public interface IHealthSource
{
    /// <summary>Alle bekannten Datentypen, auch ohne Freigabe.</summary>
    IReadOnlyList<DataType> DataTypes { get; }

    /// <summary>Datentypen, die der Nutzer freigegeben hat. Leer, wenn keine Anmeldung vorliegt.</summary>
    Task<IReadOnlyList<DataType>> GetGrantedTypesAsync(CancellationToken cancellationToken);

    /// <exception cref="HealthSourceException">Die Quelle lehnt diesen Datentyp ab oder antwortet unbrauchbar.</exception>
    /// <exception cref="ReauthorizationRequiredException">Die Anmeldung gilt nicht mehr.</exception>
    Task<IReadOnlyList<DataPoint>> FetchAsync(DataType type, DayRange range, CancellationToken cancellationToken);
}

/// <summary>GPS-Strecken, getrennt von den Messwerten, weil nicht jede Quelle sie hat.</summary>
public interface ITrackSource
{
    Task<bool> IsGrantedAsync(CancellationToken cancellationToken);

    /// <returns>TCX-Dokument oder null, wenn es zu dem Training keines gibt.</returns>
    /// <exception cref="UnreadableTrackException">Die Datei zu diesem Training ist beschädigt.</exception>
    Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken);
}

/// <summary>Die Anmeldung eines Kontos bei seiner Quelle.</summary>
public interface ISourceConnection : IDisposable
{
    /// <summary>Gesetzt, nachdem die Quelle die Anmeldung abgelehnt hat. Der Nutzer muss sich neu anmelden.</summary>
    bool IsExpired { get; }

    /// <summary>Löscht die Anmeldung lokal und widerruft sie bei der Quelle.</summary>
    /// <returns>false, wenn die Quelle den Widerruf nicht bestätigt hat.</returns>
    Task<bool> DisconnectAsync(CancellationToken cancellationToken);
}

public class HealthSourceException : Exception
{
    public HealthSourceException(string message)
        : base(message)
    {
    }

    public HealthSourceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>Betrifft nur ein Training, die übrigen Strecken lassen sich trotzdem abrufen.</summary>
public sealed class UnreadableTrackException(string message, Exception innerException) : Exception(message, innerException);

/// <summary>Die Quelle nimmt vorerst keine Anfragen an. Das gilt für das ganze Konto, nicht nur für einen Datentyp.</summary>
public sealed class RetryLaterException(string message, DateTimeOffset retryAt) : Exception(message)
{
    /// <summary>Vorher darf der Collector nichts anfragen.</summary>
    public DateTimeOffset RetryAt { get; } = retryAt;
}

public sealed class ReauthorizationRequiredException(string message) : Exception(message);
