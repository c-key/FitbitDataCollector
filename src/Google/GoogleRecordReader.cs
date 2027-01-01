using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using static HealthDataCollector.Google.JsonValues;

namespace HealthDataCollector.Google;

public sealed class GoogleRecordReader : IRecordReader
{
    public SleepSession? ReadSleep(StoredRecord stored)
    {
        using var json = JsonDocument.Parse(stored.Json);
        if (Find(json.RootElement, "sleep") is not { } sleep)
        {
            return null;
        }

        var stages = new List<SleepStage>();
        if (Find(sleep, "stages") is { ValueKind: JsonValueKind.Array } list)
        {
            foreach (var stage in list.EnumerateArray())
            {
                if (LocalTime(stage, "startTime", "startUtcOffset") is { } start
                    && LocalTime(stage, "endTime", "endUtcOffset") is { } end)
                {
                    stages.Add(new SleepStage(start, end, ReadKind(Text(stage, "type"))));
                }
            }
        }

        return new SleepSession(
            stored.LocalStart,
            stored.LocalEnd,
            Find(sleep, "metadata.nap") is { ValueKind: JsonValueKind.True },
            Number(sleep, "summary.minutesAsleep"),
            stages);
    }

    public ExerciseSession? ReadExercise(StoredRecord stored)
    {
        using var json = JsonDocument.Parse(stored.Json);
        if (Find(json.RootElement, "exercise") is not { } exercise)
        {
            return null;
        }

        return new ExerciseSession(
            stored.LocalStart,
            Text(exercise, "displayName") ?? Text(exercise, "exerciseType") ?? "Training",
            Seconds(exercise, "activeDuration") / 60,
            Number(exercise, "metricsSummary.distanceMillimeters") / 1e6,
            Number(exercise, "metricsSummary.caloriesKcal"),
            Number(exercise, "metricsSummary.averageHeartRateBeatsPerMinute"));
    }

    private static DateTime? LocalTime(JsonElement element, string timePath, string offsetPath) =>
        LocalTimestamp(element, timePath, offsetPath)?.DateTime;

    private static SleepStageKind ReadKind(string? type) => type switch
    {
        "AWAKE" or "RESTLESS" => SleepStageKind.Awake,
        "LIGHT" => SleepStageKind.Light,
        "DEEP" => SleepStageKind.Deep,
        "REM" => SleepStageKind.Rem,
        _ => SleepStageKind.Asleep,
    };
}
