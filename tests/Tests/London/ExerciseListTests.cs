using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using NSubstitute;

namespace HealthDataCollector.Tests.London;

public class ExerciseListTests
{
    private static readonly DateTime Noon = new(2026, 7, 15, 12, 0, 0);
    private static readonly DayRange Day = new(new(2026, 7, 15), new(2026, 7, 16));

    [Fact]
    public void Detected_activities_are_listed_unless_they_belong_to_a_training()
    {
        var training = new StoredRecord("1", Noon, Noon.AddMinutes(30), 120, "training", true);
        var day = new StoredRecord(null, Noon.Date, Noon.Date.AddDays(1), 0, "day", false);
        var queries = Substitute.For<IHealthQueries>();
        queries.GetRecords("exercise", Day, 10).Returns([training]);
        queries.GetRecords("daily-activity", Day, 10).Returns([day]);
        var records = Substitute.For<IRecordReader>();
        records.ReadExercise(training).Returns(new ExerciseSession(Noon, "Lauf", 30, 5, 300, 140));
        records.ReadDetectedActivities(day).Returns(
        [
            new DetectedActivity(Noon.AddHours(-2), Noon.AddHours(-1), 120, "Gehen"),
            new DetectedActivity(Noon.AddMinutes(1), Noon.AddMinutes(29), 120, "Laufen"),
            new DetectedActivity(Noon.AddMinutes(30), Noon.AddMinutes(50), 120, "Gehen"),
        ]);

        var entries = new ExerciseList(queries, records).Get(Day, 10);

        Assert.Equal([(Noon.AddMinutes(30), true), (Noon, false), (Noon.AddHours(-2), true)], entries.Select(e => (e.Session.Start, e.IsDetected)));
        Assert.Equal([null, "1", null], entries.Select(e => e.Track));
        Assert.Equal(60, entries[2].Session.Minutes);
    }
}
