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
        var stored = new StoredRecord(null, new DateTime(2026, 6, 15, 23, 0, 0), new DateTime(2026, 6, 16, 7, 0, 0), """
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

    private static DataPoint? Parse(string typeId, string json) =>
        DataPointParser.Parse(GoogleDataTypeCatalog.All.Single(t => t.Id == typeId), JsonDocument.Parse(json).RootElement);
}
