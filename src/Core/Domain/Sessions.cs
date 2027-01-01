namespace FitbitDataCollector.Core.Domain;

public enum SleepStageKind
{
    Awake,
    Light,
    Deep,
    Rem,

    /// <summary>Schlaf ohne erkannte Phase, z. B. bei kurzen Nickerchen.</summary>
    Asleep,
}

public readonly record struct SleepStage(DateTime Start, DateTime End, SleepStageKind Kind);

public sealed record SleepSession(DateTime Start, DateTime End, bool IsNap, double? MinutesAsleep, IReadOnlyList<SleepStage> Stages);

public sealed record ExerciseSession(
    DateTime Start,
    string Title,
    double? Minutes,
    double? DistanceKm,
    double? Calories,
    double? AverageHeartRate);
