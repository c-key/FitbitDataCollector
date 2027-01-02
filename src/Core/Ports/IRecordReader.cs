using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>Übersetzt gespeicherte Originale. Nur die Quelle kennt ihr eigenes Format.</summary>
public interface IRecordReader
{
    SleepSession? ReadSleep(StoredRecord stored);

    ExerciseSession? ReadExercise(StoredRecord stored);

    /// <summary>Erkannte Aktivitäten eines Tages.</summary>
    /// <param name="stored">Ein Eintrag des Datentyps „daily-activity“.</param>
    IReadOnlyList<DetectedActivity> ReadDetectedActivities(StoredRecord stored);

    /// <returns>null, wenn die Quelle keine EKGs liefert.</returns>
    Electrocardiogram? ReadElectrocardiogram(StoredRecord stored);

    /// <returns>null, wenn die Quelle keine Hinweise auf unregelmäßigen Herzrhythmus liefert.</returns>
    RhythmNotification? ReadRhythmNotification(StoredRecord stored);
}
