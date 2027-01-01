using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>Schreibseite des Speichers für Abruf und Import.</summary>
public interface IHealthArchive
{
    /// <summary>
    /// Ersetzt die Tage, für die Punkte vorliegen. Tage ohne Punkte bleiben unverändert,
    /// damit das Archiv nichts verliert, wenn die Quelle alte Daten nicht mehr liefert.
    /// </summary>
    void ReplaceDays(DataType type, IReadOnlyList<DataPoint> points);

    /// <summary>
    /// Ersetzt die Messreihen aus einer Exportdatei vom ersten bis zum letzten Tag der Datei. So erzeugt ein zweiter Import
    /// nichts doppelt, und in der App gelöschte Einträge verschwinden auch hier. Andere Quellen bleiben unverändert.
    /// Notizen ersetzt der Import ebenso, aber nur zu den Themen, die in der Datei vorkommen.
    /// </summary>
    void ReplaceImport(string source, IReadOnlyList<DataPoint> points, IReadOnlyList<Note> notes);

    /// <summary>Legt fest, welche Quelle an Tagen mit mehreren gilt.</summary>
    void PreferSource(string metricKey, string source);

    DateOnly? GetLastDayWithData(DataType type);

    SyncProgress? GetProgress(string dataTypeId);

    void SaveProgress(string dataTypeId, SyncProgress progress);

    /// <param name="error">null nach einem erfolgreichen Abruf.</param>
    void SaveOutcome(string dataTypeId, DateTimeOffset at, string? error);

    IReadOnlyList<string> GetExercisesWithoutTrack(int limit);

    /// <param name="tcx">null merkt sich, dass es keine Strecke gibt.</param>
    void SaveTrack(string exerciseName, string? tcx);
}
