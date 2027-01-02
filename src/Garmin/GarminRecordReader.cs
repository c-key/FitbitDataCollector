using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

public sealed class GarminRecordReader : IRecordReader
{
    private static readonly (SleepStageKind Kind, string Field)[] Totals =
    [
        (SleepStageKind.Deep, "deepSleepSeconds"),
        (SleepStageKind.Light, "lightSleepSeconds"),
        (SleepStageKind.Rem, "remSleepSeconds"),
        (SleepStageKind.Awake, "awakeSleepSeconds"),
        (SleepStageKind.Asleep, "unmeasurableSleepSeconds"),
    ];

    private static readonly Dictionary<string, string> Titles = new(StringComparer.OrdinalIgnoreCase)
    {
        ["walking"] = "Gehen",
        ["running"] = "Laufen",
        ["cycling"] = "Radfahren",
        ["swimming"] = "Schwimmen",
        ["elliptical"] = "Crosstrainer",
        ["hiking"] = "Wandern",
    };

    /// <summary>Die Personal API nennt Schlafphasen nur als Summe je Nacht, deshalb bleibt die Liste der Phasen leer.</summary>
    public SleepSession? ReadSleep(StoredRecord stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        using var json = JsonDocument.Parse(stored.Json);
        var nap = Number(json.RootElement, "napTimeSec");
        var seconds = nap ?? Number(json.RootElement, "sleepTimeSeconds");
        return new SleepSession(stored.LocalStart, stored.LocalEnd, nap is not null, seconds / 60, [])
        {
            Totals =
            [
                .. from total in Totals
                   let duration = Number(json.RootElement, total.Field)
                   where duration > 0
                   select new SleepStageTotal(total.Kind, duration.Value / 60),
            ],
        };
    }

    /// <summary>Die Personal API bietet keine EKGs an.</summary>
    public Electrocardiogram? ReadElectrocardiogram(StoredRecord stored) => null;

    /// <summary>Die Personal API bietet keine Hinweise auf unregelmäßigen Herzrhythmus an.</summary>
    public RhythmNotification? ReadRhythmNotification(StoredRecord stored) => null;

    /// <summary>
    /// Einen eigenen Abruf für erkannte Aktivitäten gibt es nicht. Sie stehen nur bei den Ereignissen, die Body Battery verändert haben.
    /// </summary>
    public IReadOnlyList<DetectedActivity> ReadDetectedActivities(StoredRecord stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        using var json = JsonDocument.Parse(stored.Json);
        return
        [
            .. from activity in GarminParser.List(json.RootElement, "bodyBattery.activityEvents")
               where Text(activity, "eventType")?.Contains("ACTIVITY", StringComparison.OrdinalIgnoreCase) == true
               let start = GarminTime.Local(activity, "eventStartTimeGmt", "eventStartTimeLocal", TimeZoneInfo.Local)
               let duration = Number(activity, "durationInMillis")
               where start is not null && duration > 0
               select new DetectedActivity(
                   start.Value.DateTime,
                   start.Value.DateTime.AddMilliseconds(duration.Value),
                   (int)start.Value.Offset.TotalMinutes,
                   ReadTitle(activity)),
        ];
    }

    public ExerciseSession? ReadExercise(StoredRecord stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        using var json = JsonDocument.Parse(stored.Json);
        var activity = json.RootElement;
        return new ExerciseSession(
            stored.LocalStart,
            Text(activity, "activityName") ?? Text(activity, "activityType.typeKey") ?? "Training",
            Number(activity, "duration") / 60,
            Number(activity, "distance") / 1000,
            Number(activity, "calories"),
            Number(activity, "averageHR"));
    }

    private static string ReadTitle(JsonElement activity) =>
        Text(activity, "activityName") is { Length: > 0 } name
            ? name
            : Titles.GetValueOrDefault(Text(activity, "activityType") ?? "", "Aktivität");
}
