using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

public sealed class GarminRecordReader : IRecordReader
{
    /// <summary>Die Personal API nennt Schlafphasen nur als Summe je Nacht, deshalb bleibt die Liste der Phasen leer.</summary>
    public SleepSession? ReadSleep(StoredRecord stored)
    {
        ArgumentNullException.ThrowIfNull(stored);
        using var json = JsonDocument.Parse(stored.Json);
        var nap = Number(json.RootElement, "napTimeSec");
        var seconds = nap ?? Number(json.RootElement, "sleepTimeSeconds");
        return new SleepSession(stored.LocalStart, stored.LocalEnd, nap is not null, seconds / 60, []);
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
}
