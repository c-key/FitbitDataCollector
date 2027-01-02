using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

public class DataPointParserTests
{
    private static readonly TimeZoneInfo Summer = TimeZoneInfo.CreateCustomTimeZone("Sommerzeit", TimeSpan.FromHours(2), "Sommerzeit", "Sommerzeit");

    [Theory]
    [InlineData("", 14, 120)]
    [InlineData(",\"startUtcOffset\":\"0s\",\"endUtcOffset\":\"0s\"", 14, 120)]
    [InlineData(",\"startUtcOffset\":\"32400s\",\"endUtcOffset\":\"32400s\"", 21, 540)]
    public void Ecg_without_an_offset_uses_the_time_zone_of_the_collector(string offsets, int hour, int minutes)
    {
        var point = Parse("electrocardiogram", $$"""
            {"name":"ekg-1","electrocardiogram":{"interval":{"startTime":"2026-06-15T12:00:00Z","endTime":"2026-06-15T12:00:00Z"{{offsets}} },"beatsPerMinuteAvg":"64"} }
            """);

        Assert.NotNull(point);
        Assert.Equal(new DateTime(2026, 6, 15, hour, 0, 0), point.LocalStart);
        Assert.Equal(point.LocalStart, point.LocalEnd);
        Assert.Equal(minutes, point.OffsetMinutes);
        Assert.Equal([new MetricValue("ecg_heart_rate", 64)], point.Values);
        Assert.Contains("ekg-1", point.Json);
    }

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
    public void Zero_means_the_watch_could_not_measure_the_vital_sign()
    {
        var point = Parse("daily-heart-rate-variability", """
            {"dailyHeartRateVariability":{"date":{"year":2026,"month":6,"day":15},"averageHeartRateVariabilityMilliseconds":0,"entropy":2.5}}
            """);

        Assert.NotNull(point);
        Assert.Equal([new MetricValue("hrv_entropy", 2.5)], point.Values);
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

    [Fact]
    public void Nutrients_get_the_unit_that_is_usual_for_them()
    {
        var point = Parse("nutrition-log", """
            {"nutritionLog":{"interval":{"startTime":"2026-06-15T10:00:00Z","endTime":"2026-06-15T10:30:00Z"},
              "nutrients":[{"nutrient":"DIETARY_FIBER","quantity":{"grams":8}},{"nutrient":"CAFFEINE","quantity":{"grams":0.095}},
                           {"nutrient":"VITAMIN_D","quantity":{"grams":0.00002}}]}}
            """);

        Assert.Equal(
            [("nutrition_fiber", 8), ("nutrition_caffeine", 95), ("nutrition_vitamin_d", 20)],
            point!.Values.Select(v => (v.MetricKey, Math.Round(v.Value, 6))));
    }

    [Fact]
    public void Training_has_running_values_in_usual_units()
    {
        var point = Parse("exercise", """
            {"exercise":{"interval":{"startTime":"2026-06-15T10:00:00Z","endTime":"2026-06-15T10:30:00Z"},"activeDuration":"1800s",
              "metricsSummary":{"averageHeartRateBeatsPerMinute":"145","averageSpeedMillimetersPerSecond":2500,"elevationGainMillimeters":12500,
                "runVo2Max":47.5,"heartRateZoneDurations":{"vigorousTime":"600s"},
                "mobilityMetrics":{"avgGroundContactTimeDuration":"0.245s","avgStrideLengthMillimeters":"950","avgVerticalOscillationMillimeters":"82"}}}}
            """)!;

        var values = point.Values.ToDictionary(v => v.MetricKey, v => Math.Round(v.Value, 6));
        Assert.Equal(145, values["exercise_heart_rate"]);
        Assert.Equal(9, values["exercise_speed"]);
        Assert.Equal(12.5, values["exercise_elevation_gain"]);
        Assert.Equal(245, values["exercise_ground_contact"]);
        Assert.Equal(95, values["exercise_stride_length"]);
        Assert.Equal(8.2, values["exercise_vertical_oscillation"]);
        Assert.Equal(47.5, values["exercise_vo2_max_run"]);
        Assert.Equal(10, values["exercise_zone_vigorous"]);
    }

    [Fact]
    public void Active_zone_minutes_are_counted_in_total_and_in_their_zone()
    {
        var point = Parse("active-zone-minutes", """
            {"activeZoneMinutes":{"interval":{"startTime":"2026-06-15T10:00:00Z","endTime":"2026-06-15T10:01:00Z"},"heartRateZone":"CARDIO","activeZoneMinutes":"2"}}
            """)!;

        Assert.Equal([("active_zone_minutes", 2), ("active_zone_minutes_cardio", 2)], point.Values.Select(v => (v.MetricKey, v.Value)));
    }

    [Fact]
    public void Skin_and_device_temperature_are_told_apart()
    {
        var point = Parse("skin-temperature-sensors", """
            {"skinTemperatureSensors":{"sampleTime":{"physicalTime":"2026-06-15T10:00:00Z"},"sensorData":[
              {"metadata":{"sensorType":"INTERNAL_DEVICE_TEMPERATURE_SENSOR"},"temperatureCelsius":31},
              {"metadata":{"sensorType":"SKIN_TEMPERATURE_SENSOR"},"temperatureCelsius":33.5}]}}
            """)!;

        Assert.Equal([("skin_temperature_sensor", 33.5), ("device_temperature", 31)], point.Values.Select(v => (v.MetricKey, v.Value)));
    }

    [Fact]
    public void Heart_rate_zones_of_the_day_name_their_limits()
    {
        var point = Parse("daily-heart-rate-zones", """
            {"dailyHeartRateZones":{"date":{"year":2026,"month":6,"day":15},
              "heartRateZones":[{"heartRateZoneType":"LIGHT","minBeatsPerMinute":"30","maxBeatsPerMinute":"110"},
                                {"heartRateZoneType":"PEAK","minBeatsPerMinute":"165","maxBeatsPerMinute":"220"}]}}
            """)!;

        Assert.Equal([("zone_start_light", 30), ("zone_start_peak", 165), ("zone_end_peak", 220)], point.Values.Select(v => (v.MetricKey, v.Value)));
    }

    private static DataPoint? Parse(string typeId, string json) =>
        DataPointParser.Parse(GoogleDataTypeCatalog.All.Single(t => t.Id == typeId), JsonDocument.Parse(json).RootElement, Summer);
}
