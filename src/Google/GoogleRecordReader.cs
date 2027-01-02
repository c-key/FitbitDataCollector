using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Google;

public sealed class GoogleRecordReader : IRecordReader
{
    /// <summary>Google nennt keine getrennte Liste erkannter Aktivitäten.</summary>
    public IReadOnlyList<DetectedActivity> ReadDetectedActivities(StoredRecord stored) => [];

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

    public Electrocardiogram? ReadElectrocardiogram(StoredRecord stored)
    {
        using var json = JsonDocument.Parse(stored.Json);
        if (Find(json.RootElement, "electrocardiogram") is not { } ecg)
        {
            return null;
        }

        // Ohne Takt oder Teiler sind die Rohwerte keine Kurve in Millivolt über Sekunden.
        var hertz = (int)(Number(ecg, "samplingFrequencyHertz") ?? 0);
        var divisor = Number(ecg, "millivoltsScalingFactor") ?? 0;
        var isUsable = hertz > 0 && divisor > 0 && Find(ecg, "waveformSamples") is { ValueKind: JsonValueKind.Array };
        return new Electrocardiogram(
            stored.LocalStart,
            ReadResult(Text(ecg, "resultClassification")),
            Number(ecg, "beatsPerMinuteAvg"),
            Text(ecg, "medicalDeviceInfo.deviceModel"),
            isUsable ? hertz : 0,
            isUsable ? [.. ecg.GetProperty("waveformSamples").EnumerateArray().Select(v => Math.Round(v.GetDouble() / divisor, 4))] : []);
    }

    public RhythmNotification? ReadRhythmNotification(StoredRecord stored)
    {
        using var json = JsonDocument.Parse(stored.Json);
        if (Find(json.RootElement, "irregularRhythmNotification") is not { } notification)
        {
            return null;
        }

        var windows = Items(notification, "alertWindows").Where(w => Find(w, "positive") is not { ValueKind: JsonValueKind.False }).ToList();
        var heartRates = windows.SelectMany(w => Items(w, "heartBeats")).Select(b => Number(b, "beatsPerMinute")).ToList();
        return new RhythmNotification(
            stored.LocalStart,
            stored.LocalEnd,
            windows.Count,
            heartRates.Min(),
            heartRates.Max(),
            Text(notification, "medicalDeviceInfo.deviceModel"));
    }

    private static JsonElement.ArrayEnumerator Items(JsonElement element, string path) =>
        Find(element, path) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : default;

    private static DateTime? LocalTime(JsonElement element, string timePath, string offsetPath) =>
        LocalTimestamp(element, timePath, offsetPath)?.DateTime;

    private static EcgResult ReadResult(string? classification) => classification switch
    {
        "NORMAL_SINUS_RHYTHM" => EcgResult.SinusRhythm,
        "ATRIAL_FIBRILLATION" => EcgResult.AtrialFibrillation,
        "INCONCLUSIVE" => EcgResult.Inconclusive,
        "INCONCLUSIVE_HIGH_HEART_RATE" => EcgResult.HighHeartRate,
        "INCONCLUSIVE_LOW_HEART_RATE" => EcgResult.LowHeartRate,
        "UNREADABLE" => EcgResult.Unreadable,
        "NOT_ANALYZED" => EcgResult.NotAnalyzed,
        _ => EcgResult.Unknown,
    };

    private static SleepStageKind ReadKind(string? type) => type switch
    {
        "AWAKE" or "RESTLESS" => SleepStageKind.Awake,
        "LIGHT" => SleepStageKind.Light,
        "DEEP" => SleepStageKind.Deep,
        "REM" => SleepStageKind.Rem,
        _ => SleepStageKind.Asleep,
    };
}
