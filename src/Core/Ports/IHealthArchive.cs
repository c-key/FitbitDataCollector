using FitbitDataCollector.Core.Domain;

namespace FitbitDataCollector.Core.Ports;

/// <summary>Schreibseite des Speichers, nur der Abruf benutzt sie.</summary>
public interface IHealthArchive
{
    /// <summary>
    /// Ersetzt die Tage, für die Punkte vorliegen. Tage ohne Punkte bleiben unverändert,
    /// damit das Archiv nichts verliert, wenn die Quelle alte Daten nicht mehr liefert.
    /// </summary>
    void ReplaceDays(DataType type, IReadOnlyList<DataPoint> points);

    DateOnly? GetLastDayWithData(DataType type);

    SyncProgress? GetProgress(string dataTypeId);

    void SaveProgress(string dataTypeId, SyncProgress progress);

    /// <param name="error">null nach einem erfolgreichen Abruf.</param>
    void SaveOutcome(string dataTypeId, DateTimeOffset at, string? error);

    IReadOnlyList<string> GetExercisesWithoutTrack(int limit);

    /// <param name="tcx">null merkt sich, dass es keine Strecke gibt.</param>
    void SaveTrack(string exerciseName, string? tcx);
}
