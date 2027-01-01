using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <param name="Path">Weg zum Feld, nur Namen.</param>
/// <param name="Kind">Art des Inhalts, z. B. „Zahl“.</param>
public sealed record ResponseField(string Path, string Kind);

/// <summary>Sucht in Antworten der Quelle nach Feldern, die in ihrer Beschreibung fehlen. Werte gibt die Suche nie heraus.</summary>
public interface IFieldInspector
{
    bool CanInspect(DataType type);

    /// <returns>null, wenn die Quelle zu diesem Tag nichts hat.</returns>
    /// <exception cref="HealthSourceException">Die Quelle lehnt diesen Datentyp ab oder antwortet unbrauchbar.</exception>
    Task<IReadOnlyList<ResponseField>?> FindUndocumentedFieldsAsync(DataType type, DateOnly day, CancellationToken cancellationToken);
}
