namespace HealthDataCollector.Core.Domain;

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

/// <summary>Dauer einer Phase über den ganzen Schlaf, wenn die Quelle keine Uhrzeiten nennt.</summary>
public readonly record struct SleepStageTotal(SleepStageKind Kind, double Minutes);

public sealed record SleepSession(DateTime Start, DateTime End, bool IsNap, double? MinutesAsleep, IReadOnlyList<SleepStage> Stages)
{
    public IReadOnlyList<SleepStageTotal> Totals { get; init; } = [];
}

public sealed record ExerciseSession(
    DateTime Start,
    string Title,
    double? Minutes,
    double? DistanceKm,
    double? Calories,
    double? AverageHeartRate);

/// <summary>Eine Bewegung, die die Uhr ohne gestartetes Training erkannt hat.</summary>
public sealed record DetectedActivity(DateTime Start, DateTime End, int OffsetMinutes, string Title);
