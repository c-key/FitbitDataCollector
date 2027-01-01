using FitbitDataCollector.Core.Domain;

namespace FitbitDataCollector.Core.Ports;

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
    Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken);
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

public sealed class ReauthorizationRequiredException(string message) : Exception(message);
