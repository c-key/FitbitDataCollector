using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="Track">Kennung der GPS-Strecke, null ohne Strecke.</param>
/// <param name="IsDetected">Die Uhr hat die Aktivität selbst erkannt, niemand hat ein Training gestartet.</param>
public sealed record ExerciseEntry(ExerciseSession Session, DateTime End, int OffsetMinutes, string? Track, bool IsDetected);

/// <summary>Trainings und von der Uhr erkannte Aktivitäten in einer Liste, das neueste zuerst.</summary>
public sealed class ExerciseList(IHealthQueries queries, IRecordReader records)
{
    public IReadOnlyList<ExerciseEntry> Get(DayRange range, int limit)
    {
        var trainings = (
            from stored in queries.GetRecords("exercise", range, limit)
            let session = records.ReadExercise(stored)
            where session is not null
            select new ExerciseEntry(session, stored.LocalEnd, stored.OffsetMinutes, stored.HasTrack ? stored.Name : null, false)).ToList();

        // Auch ein gestartetes Training kann bei den erkannten Aktivitäten stehen. Es soll nicht doppelt in der Liste stehen.
        var detected =
            from activity in queries.GetRecords("daily-activity", range, limit).SelectMany(records.ReadDetectedActivities).Distinct()
            where !trainings.Any(t => activity.Start < t.End && t.Session.Start < activity.End)
            let minutes = (activity.End - activity.Start).TotalMinutes
            select new ExerciseEntry(
                new ExerciseSession(activity.Start, activity.Title, minutes, null, null, null), activity.End, activity.OffsetMinutes, null, true);

        return [.. trainings.Concat(detected).OrderByDescending(e => e.Session.Start).Take(limit)];
    }
}
