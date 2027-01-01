using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

public class DataPointParserTests
{
    [Fact]
    public void Sample_is_stored_in_local_time_with_its_offset()
    {
        var point = Parse("heart-rate", """
            {"heartRate":{"sampleTime":{"physicalTime":"2026-06-15T22:30:00Z","utcOffset":"7200s"},"beatsPerMinute":"61"}}
            """);

        Assert.NotNull(point);
        Assert.Equal(new DateTime(2026, 6, 16, 0, 30, 0), point.LocalTime);
        Assert.Equal(new DateOnly(2026, 6, 16), point.Day);
        Assert.Equal(120, point.OffsetMinutes);
        Assert.Equal([new MetricValue("heart_rate", 61)], point.Values);
    }

    [Fact]
    public void Sleep_belongs_to_the_day_it_ends()
    {
        var point = Parse("sleep", """
            {"sleep":{"interval":{"startTime":"2026-06-15T21:00:00Z","startUtcOffset":"7200s","endTime":"2026-06-16T05:00:00Z","endUtcOffset":"7200s"},
             "summary":{"minutesAsleep":"430","minutesAwake":"50"}}}
            """);

        Assert.NotNull(point);
        Assert.Equal(new DateOnly(2026, 6, 16), point.Day);
        Assert.Equal(new DateTime(2026, 6, 15, 23, 0, 0), point.LocalStart);
        Assert.Contains(new MetricValue("sleep_asleep", 430), point.Values);
        Assert.NotNull(point.Json);
    }

    [Fact]
    public void Daily_value_covers_the_whole_day()
    {
        var point = Parse("daily-resting-heart-rate", """
            {"name":"punkt-1","dailyRestingHeartRate":{"date":{"year":2026,"month":6,"day":15},"beatsPerMinute":"55"}}
            """);

        Assert.NotNull(point);
        Assert.Equal(new DateTime(2026, 6, 15), point.LocalStart);
        Assert.Equal(new DateTime(2026, 6, 16), point.LocalEnd);
        Assert.Equal([new MetricValue("resting_heart_rate", 55)], point.Values);
        Assert.Equal("punkt-1", point.Name);
    }

    [Fact]
    public void Training_belongs_to_the_day_it_starts_and_knows_its_track()
    {
        var point = Parse("exercise", """
            {"dataPointName":"lauf-1","name":"anders","exercise":{"interval":{"startTime":"2026-06-15T21:30:00Z","startUtcOffset":"7200s","endTime":"2026-06-15T22:30:00Z","endUtcOffset":"7200s"},
             "activeDuration":"3000s","exerciseMetadata":{"hasGps":true}}}
            """);

        Assert.NotNull(point);
        Assert.Equal(new DateOnly(2026, 6, 15), point.Day);
        Assert.Equal(new DateTime(2026, 6, 16, 0, 30, 0), point.LocalEnd);
        Assert.Equal("lauf-1", point.Name);
        Assert.True(point.HasTrack);
        Assert.Contains(new MetricValue("exercise_minutes", 50), point.Values);
    }

    [Fact]
    public void Calories_are_assigned_to_their_heart_rate_zone()
    {
        var point = Parse("calories-in-heart-rate-zone", """
            {"civilStartTime":{"date":{"year":2026,"month":6,"day":15}},"caloriesInHeartRateZone":{"caloriesInHeartRateZones":[
             {"heartRateZone":"PEAK","kcal":20},{"heartRateZone":"LIGHT","kcal":300}]}}
            """);

        Assert.NotNull(point);
        Assert.Equal([new MetricValue("calories_zone_light", 300), new MetricValue("calories_zone_peak", 20)], point.Values);
    }

    [Fact]
    public void Original_is_not_kept_for_dense_types()
    {
        var point = Parse("heart-rate", """{"heartRate":{"sampleTime":{"physicalTime":"2026-06-15T05:00:00Z"},"beatsPerMinute":"61"}}""");

        Assert.NotNull(point);
        Assert.Null(point.Json);
        Assert.False(point.HasTrack);
    }

    [Fact]
    public void Units_are_converted()
    {
        var point = Parse("weight", """
            {"weight":{"sampleTime":{"physicalTime":"2026-06-15T05:00:00Z","utcOffset":"7200s"},"weightGrams":78250}}
            """);

        Assert.NotNull(point);
        Assert.Equal(78.25, Assert.Single(point.Values).Value, 6);
    }

    [Theory]
    [InlineData("""{"heartRate":{"beatsPerMinute":"61"}}""")]
    [InlineData("""{"steps":{"count":"5"}}""")]
    [InlineData("{}")]
    public void Point_without_time_or_payload_is_ignored(string json) => Assert.Null(Parse("heart-rate", json));

    [Fact]
    public void Value_that_is_not_a_finite_number_is_left_out()
    {
        var point = Parse("heart-rate", """
            {"heartRate":{"sampleTime":{"physicalTime":"2026-06-15T05:00:00Z"},"beatsPerMinute":"NaN"}}
            """);

        Assert.NotNull(point);
        Assert.Empty(point.Values);
    }

    [Fact]
    public void Sleep_record_is_read_back_with_stages()
    {
        var stored = new StoredRecord(null, new DateTime(2026, 6, 15, 23, 0, 0), new DateTime(2026, 6, 16, 7, 0, 0), 120, """
            {"sleep":{"metadata":{"nap":true},"summary":{"minutesAsleep":"430"},"stages":[
             {"type":"REM","startTime":"2026-06-15T21:00:00Z","startUtcOffset":"7200s","endTime":"2026-06-15T21:30:00Z","endUtcOffset":"7200s"}]}}
            """, HasTrack: false);

        var sleep = new GoogleRecordReader().ReadSleep(stored);

        Assert.NotNull(sleep);
        Assert.True(sleep.IsNap);
        Assert.Equal(430, sleep.MinutesAsleep);
        Assert.Equal(
            new SleepStage(new DateTime(2026, 6, 15, 23, 0, 0), new DateTime(2026, 6, 15, 23, 30, 0), SleepStageKind.Rem),
            Assert.Single(sleep.Stages));
    }

    [Theory]
    [InlineData("AWAKE", SleepStageKind.Awake)]
    [InlineData("RESTLESS", SleepStageKind.Awake)]
    [InlineData("LIGHT", SleepStageKind.Light)]
    [InlineData("DEEP", SleepStageKind.Deep)]
    [InlineData("ASLEEP", SleepStageKind.Asleep)]
    public void Sleep_stages_are_translated(string type, SleepStageKind expected)
    {
        var stored = Stored($$$"""
            {"sleep":{"stages":[{"type":"{{{type}}}","startTime":"2026-06-15T21:00:00Z","endTime":"2026-06-15T21:30:00Z"}]}}
            """);

        Assert.Equal(expected, Assert.Single(new GoogleRecordReader().ReadSleep(stored)!.Stages).Kind);
    }

    [Theory]
    [InlineData("\"displayName\":\"Abendlauf\",\"exerciseType\":\"RUNNING\",", "Abendlauf")]
    [InlineData("\"exerciseType\":\"RUNNING\",", "RUNNING")]
    [InlineData("", "Training")]
    public void Training_record_is_read_back_in_display_units(string names, string title)
    {
        var stored = Stored($$$"""
            {"exercise":{{{{names}}}"activeDuration":"1800s","metricsSummary":{"distanceMillimeters":5200000,"caloriesKcal":410,"averageHeartRateBeatsPerMinute":"148"} }}
            """);

        Assert.Equal(new ExerciseSession(stored.LocalStart, title, 30, 5.2, 410, 148), new GoogleRecordReader().ReadExercise(stored));
    }

    [Fact]
    public void Catalog_uses_every_metric_key_once()
    {
        var keys = GoogleDataTypeCatalog.All.SelectMany(t => t.Metrics).Select(m => m.Metric.Key).ToList();

        Assert.Equal(keys.Distinct(), keys);
    }

    [Fact]
    public void Beta_types_are_marked() => Assert.Equal(
        ["heart-rate-notification", "mindfulness-session", "running-vertical-oscillation", "skin-temperature-sensors", "speed", "step-cadence", "stride-length"],
        GoogleDataTypeCatalog.All.Select(t => t.ToDomain()).Where(t => t.IsBeta).Select(t => t.Id).Order());

    private static StoredRecord Stored(string json) =>
        new(null, new DateTime(2026, 6, 15, 18, 0, 0), new DateTime(2026, 6, 15, 19, 0, 0), 120, json, HasTrack: false);

    private static DataPoint? Parse(string typeId, string json) =>
        DataPointParser.Parse(GoogleDataTypeCatalog.All.Single(t => t.Id == typeId), JsonDocument.Parse(json).RootElement);
}
