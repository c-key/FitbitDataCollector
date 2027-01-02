using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

public class RhythmNotificationTests
{
    private static readonly DateTime Start = new(2026, 6, 15, 2, 0, 0);

    [Fact]
    public void Windows_and_heart_rate_range_are_read()
    {
        var notification = Read("""
            {"irregularRhythmNotification":{"medicalDeviceInfo":{"deviceModel":"Uhr"},"alertWindows":[
              {"positive":true,"heartBeats":[{"beatsPerMinute":88},{"beatsPerMinute":131}]},
              {"positive":false,"heartBeats":[{"beatsPerMinute":40}]},
              {"heartBeats":[{"beatsPerMinute":61}]},
              {"positive":true} ]} }
            """);

        Assert.Equal(new RhythmNotification(Start, Start.AddHours(1), 3, 61, 131, "Uhr"), notification);
    }

    [Fact]
    public void Notification_without_details_is_still_shown() =>
        Assert.Equal(new RhythmNotification(Start, Start.AddHours(1), 0, null, null, null), Read("""{"irregularRhythmNotification":{} }"""));

    [Fact]
    public void Other_records_and_garmin_have_no_notification()
    {
        Assert.Null(Read("{}"));
        Assert.Null(new GarminRecordReader().ReadRhythmNotification(Stored("{}")));
    }

    [Fact]
    public void Each_notification_counts_once()
    {
        var type = GoogleDataTypeCatalog.All.Single(t => t.Id == "irregular-rhythm-notification");
        using var json = JsonDocument.Parse("""
            {"name":"hinweis-1","irregularRhythmNotification":{"interval":{"startTime":"2026-06-15T00:00:00Z","startUtcOffset":"7200s",
             "endTime":"2026-06-15T01:00:00Z","endUtcOffset":"7200s"} } }
            """);

        var point = DataPointParser.Parse(type, json.RootElement, TimeZoneInfo.Utc);

        Assert.NotNull(point);
        Assert.Equal(Start, point.LocalStart);
        Assert.Equal([new MetricValue("irregular_rhythm_alerts", 1)], point.Values);
        Assert.Contains("hinweis-1", point.Json);
    }

    private static RhythmNotification? Read(string json) => new GoogleRecordReader().ReadRhythmNotification(Stored(json));

    private static StoredRecord Stored(string json) => new("hinweis-1", Start, Start.AddHours(1), 120, json, HasTrack: false);
}
