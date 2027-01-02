using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Antworten der Garmin Personal API werden zu denselben Messreihen wie bei Google.</summary>
public class GarminParserTests
{
    /// <summary>Selbst gebaut, weil die Namen der Zeitzonen vom Betriebssystem abhängen.</summary>
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.CreateCustomTimeZone("Berlin", TimeSpan.FromHours(1), "Berlin", "Winter", "Sommer",
    [
        TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            DateTime.MinValue.Date, DateTime.MaxValue.Date, TimeSpan.FromHours(1), LastSunday(month: 3, hour: 2), LastSunday(month: 10, hour: 3)),
    ]);

    private static readonly DateTime Midnight = new(2026, 7, 15);

    private const string DailySummary = """
        {"data":[{"calendarDate":"2026-07-15",
          "movement":{"steps":{"value":8000,"distanceInMeters":6200},"floorsAscended":{"value":4,"distanceInMeters":12.5}},
          "calories":{"burnedResting":1700,"burnedActive":400,"burnedTotal":2100,"consumedValue":null},
          "heartRate":{"restingValue":55},"stress":{"avgLevel":-1},"bodyBattery":{"maxValue":90,"minValue":20},
          "respiration":{"avgValue":14},"hydration":{"consumedInFractionalMl":1500}}]}
        """;

    [Fact]
    public void Daily_summary_has_units_of_the_shared_model()
    {
        var point = Assert.Single(Parse("daily-activity", DailySummary));

        Assert.Equal((Midnight, Midnight.AddDays(1)), (point.LocalStart, point.LocalEnd));
        Assert.Equal(8000, Value(point, "steps"));
        Assert.Equal(6.2, Value(point, "distance"), 9);
        Assert.Equal(12.5, Value(point, "elevation_gain"));
        Assert.Equal(1700, Value(point, "calories_resting"));
        Assert.NotNull(point.Json);
    }

    [Fact]
    public void Placeholders_and_missing_values_are_left_out()
    {
        var vitals = Assert.Single(Parse("daily-vitals", DailySummary));
        var nutrition = Assert.Single(Parse("daily-nutrition", DailySummary));

        Assert.Equal(["resting_heart_rate", "respiratory_rate_day", "body_battery_high", "body_battery_low"], vitals.Values.Select(v => v.MetricKey));
        Assert.Equal(["hydration"], nutrition.Values.Select(v => v.MetricKey));
        Assert.Null(vitals.Json);
    }

    [Fact]
    public void Cycle_counts_days_from_its_start()
    {
        var point = Assert.Single(Parse("menstrual-cycle", """
            {"dayLog":{"calendarDate":{"date":"2026-07-14T22:00:00Z","localDate":"2026-07-15"},"babyMovements":[{"count":3},{"count":4}]},
             "daySummary":{"startDate":{"localDate":"2026-07-06"},"dayInCycle":10,"periodLength":5,"predictedCycleLength":28,
               "predictedOvulationDate":{"localDate":"2026-07-19"},"numberOfWeek":null,
               "analysis":{"cycleTypeAnalysis":{"medianCycleLength":29}}}}
            """));

        Assert.Equal(Midnight, point.LocalStart);
        Assert.Equal(
            [("cycle_day", 10), ("period_length", 5), ("cycle_length", 28), ("cycle_length_usual", 29), ("ovulation_day", 14), ("baby_movements", 7)],
            point.Values.Select(v => (v.MetricKey, v.Value)));
    }

    [Fact]
    public void Cycle_day_without_an_entry_gets_its_date_from_the_cycle()
    {
        var point = Assert.Single(Parse("menstrual-cycle", """{"dayLog":null,"daySummary":{"startDate":{"localDate":"2026-07-06"},"dayInCycle":10}}"""));

        Assert.Equal(Midnight, point.LocalStart);
    }

    [Fact]
    public void Day_without_any_value_is_no_point() =>
        Assert.Empty(Parse("daily-nutrition", """{"data":[{"calendarDate":"2026-07-15","calories":{"consumedValue":null}}]}"""));

    [Fact]
    public void Heart_rate_columns_follow_the_description()
    {
        var points = Parse("heart-rate", """
            {"startTimestampGMT":{"date":"2026-07-14T22:00:00.0"},"startTimestampLocal":{"date":"2026-07-15T00:00:00.0"},
             "endTimestampGMT":{"date":"2026-07-15T22:00:00.0"},"endTimestampLocal":{"date":"2026-07-16T00:00:00.0"},
             "heartRateValueDescriptors":[{"index":1,"key":"timestamp"},{"index":0,"key":"heartrate"}],
             "heartRateValues":[[60,1784066400000],[null,1784066520000],[62,1784066640000],[99,1784066640000],[0,1784066760000],[61]]}
            """);

        Assert.Equal([(Midnight, 60), (Midnight.AddMinutes(4), 62)], points.Select(p => (p.LocalStart, p.Values[0].Value)));
        Assert.All(points, p => Assert.Equal(120, p.OffsetMinutes));
    }

    [Fact]
    public void Curve_recorded_while_travelling_keeps_the_local_time()
    {
        var point = Assert.Single(Parse("heart-rate", """
            {"startTimestampGMT":"2026-07-15T04:00:00.0","startTimestampLocal":"2026-07-15T00:00:00.0",
             "endTimestampGMT":"2026-07-16T04:00:00.0","endTimestampLocal":"2026-07-16T00:00:00.0",
             "heartRateValueDescriptors":[{"index":0,"key":"timestamp"},{"index":1,"key":"heartrate"}],
             "heartRateValues":[[1784088000000,60]]}
            """));

        Assert.Equal((Midnight, -240), (point.LocalStart, point.OffsetMinutes));
    }

    [Fact]
    public void Offset_changes_within_the_day_of_the_clock_change()
    {
        // 25.10.2026: Um 3 Uhr Sommerzeit (1 Uhr UTC) wird es wieder 2 Uhr.
        var points = Parse("heart-rate", """
            {"startTimestampGMT":"2026-10-24T22:00:00.0","startTimestampLocal":"2026-10-25T00:00:00.0",
             "endTimestampGMT":"2026-10-25T23:00:00.0","endTimestampLocal":"2026-10-26T00:00:00.0",
             "heartRateValueDescriptors":[{"index":0,"key":"timestamp"},{"index":1,"key":"heartrate"}],
             "heartRateValues":[[1792886400000,60],[1792893600000,61]]}
            """);

        Assert.Equal([120, 60], points.Select(p => p.OffsetMinutes));
    }

    [Fact]
    public void Body_battery_may_be_zero_but_not_negative()
    {
        var points = Parse("body-battery", """
            [{"date":"2026-07-15","startTimestampGMT":"2026-07-14T22:00:00.0","startTimestampLocal":"2026-07-15T00:00:00.0",
              "bodyBatteryValueDescriptorDTOList":[{"bodyBatteryValueDescriptorIndex":0,"bodyBatteryValueDescriptorKey":"timestamp"},
                                                   {"bodyBatteryValueDescriptorIndex":1,"bodyBatteryValueDescriptorKey":"bodyBatteryLevel"}],
              "bodyBatteryValuesArray":[[1784066400000,0],[1784066580000,-1],[1784066760000,50]]}]
            """);

        Assert.Equal([0, 50], points.Select(p => p.Values[0].Value));
    }

    [Fact]
    public void Oxygen_uses_the_hourly_averages()
    {
        var point = Assert.Single(Parse("oxygen-saturation", """
            {"startTimestampGMT":"2026-07-14T22:00:00.0","startTimestampLocal":"2026-07-15T00:00:00.0",
             "spO2HourlyAveragesDescriptorList":[{"spo2ValueDescIndex":0,"spo2ValueDescKey":"timestamp"},{"spo2ValueDescIndex":1,"spo2ValueDescKey":"spo2Level"}],
             "spO2HourlyAverages":[[1784066400000,96]],"spO2SingleValues":null}
            """));

        Assert.Equal((Midnight, 96), (point.LocalStart, point.Values[0].Value));
    }

    [Fact]
    public void Night_variability_keeps_five_minute_readings()
    {
        var points = Parse("heart-rate-variability", """
            {"hrvReadings":[{"hrvValue":48,"readingTimeGMT":"2026-07-15T00:00:00.0","readingTimeLocal":"2026-07-15T02:00:00.0"},
                            {"hrvValue":51,"readingTimeGMT":"2026-07-15T00:05:00.0","readingTimeLocal":"2026-07-15T02:05:00.0"}]}
            """);

        Assert.Equal([(Midnight.AddHours(2), 48), (Midnight.AddMinutes(125), 51)], points.Select(p => (p.LocalStart, p.Values[0].Value)));
    }

    [Fact]
    public void Night_and_naps_are_separate_sessions()
    {
        var points = Parse("sleep", Night("2026-07-15"));

        Assert.Equal([450, 30], points.Select(p => Value(p, "sleep_asleep")));
        Assert.Equal(60, Value(points[0], "sleep_deep"));
        Assert.Equal(81, Value(points[0], "sleep_score"));
        Assert.Equal((Midnight.AddHours(-1), Midnight.AddHours(7), 120), (points[0].LocalStart, points[0].LocalEnd, points[0].OffsetMinutes));
        Assert.Equal((Midnight.AddHours(14), Midnight.AddHours(14.5)), (points[1].LocalStart, points[1].LocalEnd));
    }

    [Fact]
    public void Sleep_belongs_to_the_day_garmin_names() =>
        Assert.All(Parse("sleep", Night("2026-07-16")), p => Assert.Equal(new DateOnly(2026, 7, 16), p.Day));

    [Fact]
    public void Sleep_is_readable_for_the_display()
    {
        var sessions = Parse("sleep", Night("2026-07-15")).Select(p => new GarminRecordReader().ReadSleep(Stored(p))!).ToList();

        Assert.Equal([(false, 450), (true, 30)], sessions.Select(s => (s.IsNap, s.MinutesAsleep)));
        Assert.All(sessions, s => Assert.Empty(s.Stages));
        Assert.Equal([new SleepStageTotal(SleepStageKind.Deep, 60)], sessions[0].Totals);
        Assert.Empty(sessions[1].Totals);
    }

    [Fact]
    public void Sleep_is_placed_at_the_time_of_waking_up() =>
        Assert.Equal([Midnight.AddHours(7), Midnight.AddHours(14.5)], Parse("sleep", Night("2026-07-15")).Select(p => p.LocalTime));

    [Fact]
    public void Sleep_while_travelling_keeps_the_local_time()
    {
        // New York im Sommer: vier Stunden hinter UTC, sechs hinter dem Rechner.
        var points = Parse("sleep", """
            [{"calendarDate":"2026-07-15","sleepTimeSeconds":27000,
              "sleepStartTimestampGMT":1784084400000,"sleepStartTimestampLocal":1784070000000,
              "sleepEndTimestampGMT":1784113200000,"sleepEndTimestampLocal":1784098800000,
              "dailyNapDTOS":[{"napTimeSec":1800,"napStartTimestampGMT":"2026-07-15T18:00:00.0","napEndTimestampGMT":"2026-07-15T18:30:00.0",
                "napStartTimeOffset":-240,"napEndTimeOffset":-240}]}]
            """);

        Assert.Equal([(Midnight.AddHours(-1), Midnight.AddHours(7)), (Midnight.AddHours(14), Midnight.AddHours(14.5))], points.Select(p => (p.LocalStart, p.LocalEnd)));
        Assert.All(points, p => Assert.Equal(-240, p.OffsetMinutes));
    }

    [Theory]
    [InlineData("\"elapsedDuration\":3600,\"duration\":1800,", 60)]
    [InlineData("\"duration\":1800,", 30)]
    [InlineData("", 0)]
    public void Training_while_travelling_includes_breaks(string durations, int minutes)
    {
        var point = Assert.Single(Parse("exercise", $$"""
            [{"activityId":1,{{durations}}"distance":5000,"startTimeGMT":"2026-07-15 16:00:00","startTimeLocal":"2026-07-15 12:00:00"}]
            """));

        Assert.Equal((Midnight.AddHours(12), Midnight.AddHours(12).AddMinutes(minutes), -240), (point.LocalStart, point.LocalEnd, point.OffsetMinutes));
        Assert.Equal("Training", new GarminRecordReader().ReadExercise(Stored(point))!.Title);
    }

    [Fact]
    public void Times_come_as_object_or_as_text_with_milliseconds()
    {
        var points = Parse("weight", """
            {"dailyWeightSummaries":[{"allWeightMetrics":[
              {"timestampGMT":{"date":"2026-07-15T12:00:00.0"},"date":{"date":"2026-07-15T08:00:00.0"},"weight":80500},
              {"timestampGMT":"1784120400000","date":"1784106000000","weight":80500},
              {"timestampGMT":0,"date":0,"weight":80500}]}]}
            """);

        Assert.Equal([(Midnight.AddHours(8), -240), (Midnight.AddHours(9), -240)], points.Select(p => (p.LocalStart, p.OffsetMinutes)));
    }

    [Fact]
    public void Only_single_measurements_keep_the_original()
    {
        var weights = Parse("weight", """{"dailyWeightSummaries":[{"allWeightMetrics":[{"timestampGMT":1784095200000,"weight":80500},{"timestampGMT":1784095260000}]}]}""");
        var readings = Parse("heart-rate-variability", """{"hrvReadings":[{"hrvValue":48,"readingTimeGMT":"2026-07-15T00:00:00.0"}]}""");

        Assert.NotNull(Assert.Single(weights).Json);
        Assert.Null(Assert.Single(readings).Json);
    }

    [Theory]
    [InlineData("\"Abendrunde\"", "Abendrunde")]
    [InlineData("null", "running")]
    public void Training_is_readable_for_the_display(string name, string title)
    {
        var point = Assert.Single(Parse("exercise", $$$"""
            [{"activityId":12345678901,"activityName":{{{name}}},"activityType":{"typeKey":"running"},
              "startTimeGMT":"2026-07-15 16:00:00","startTimeLocal":"2026-07-15 18:00:00",
              "duration":1800,"distance":5000,"calories":350,"averageHR":145,"vO2MaxValue":47,"hasPolyline":true}]
            """));

        var session = new GarminRecordReader().ReadExercise(Stored(point));

        Assert.Equal(("12345678901", true), (point.Name, point.HasTrack));
        Assert.Equal((5, 47), (Value(point, "exercise_distance"), Value(point, "vo2_max")));
        Assert.Equal(new ExerciseSession(Midnight.AddHours(18), title, 30, 5, 350, 145), session);
    }

    [Theory]
    [InlineData("80500")]
    [InlineData("80.5")]
    public void Weight_is_in_kilograms_whatever_garmin_sends(string weight)
    {
        var point = Assert.Single(Parse("weight", $$$"""
            {"dailyWeightSummaries":[{"allWeightMetrics":[
              {"calendarDate":"2026-07-15","date":1784102400000,"timestampGMT":1784095200000,"weight":{{{weight}}},"bodyFat":18.5,"muscleMass":null}]}]}
            """));

        Assert.Equal((80.5, 18.5), (Value(point, "weight"), Value(point, "body_fat")));
        Assert.Equal((Midnight.AddHours(8), 120, 2), (point.LocalStart, point.OffsetMinutes, point.Values.Count));
    }

    [Fact]
    public void Time_without_a_usable_offset_gets_the_zone_of_the_computer()
    {
        var point = Assert.Single(Parse("weight", """
            {"dailyWeightSummaries":[{"allWeightMetrics":[{"date":1784095200000,"timestampGMT":1784095200000,"weight":80500}]}]}
            """));

        Assert.Equal((Midnight.AddHours(8), 120), (point.LocalStart, point.OffsetMinutes));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[{}]")]
    [InlineData("""{"data":[null],"heartRateValues":[[1]],"hrvReadings":[{"hrvValue":5}],"dailyWeightSummaries":[{}]}""")]
    public void Unexpected_answers_yield_no_points(string json) =>
        Assert.All(GarminDataTypeCatalog.All, type => Assert.Empty(Parse(type.Id, json)));

    [Fact]
    public void Highest_heart_rate_is_the_single_value_and_not_the_mean()
    {
        var point = Assert.Single(Parse("daily-recovery", """
            {"calendarDate":"2026-07-15","minHeartRate":46,"maxHeartRate":151,"minAvgHeartRate":49,"maxAvgHeartRate":139}
            """));

        Assert.Equal((46, 151), (Value(point, "heart_rate_low"), Value(point, "heart_rate_peak")));
        Assert.Equal(139, Value(point, "heart_rate_max_average"));
    }

    [Fact]
    public void Detected_activities_come_from_the_body_battery_events()
    {
        var point = Assert.Single(Parse("daily-activity", """
            {"data":[{"calendarDate":"2026-07-15","movement":{"steps":{"value":9000}},"bodyBattery":{"activityEvents":[
              {"eventType":"SLEEP","eventStartTimeGmt":"2026-07-14T21:00:00.0","eventStartTimeLocal":"2026-07-14T23:00:00.0","durationInMillis":28800000},
              {"eventType":"ACTIVITY","eventStartTimeGmt":"2026-07-15T10:00:00.0","eventStartTimeLocal":"2026-07-15T12:00:00.0","activityType":"walking","durationInMillis":1200000},
              {"eventType":"ACTIVITY","eventStartTimeGmt":"2026-07-15T14:00:00.0","eventStartTimeLocal":"2026-07-15T16:00:00.0","activityName":"Hofrunde","durationInMillis":600000},
              {"eventType":"ACTIVITY","eventStartTimeGmt":"2026-07-15T15:00:00.0","eventStartTimeLocal":"2026-07-15T17:00:00.0","activityType":"other","durationInMillis":600000},
              {"eventType":"ACTIVITY","durationInMillis":600000}]}}]}
            """));

        Assert.Equal(
            [
                new(Midnight.AddHours(12), Midnight.AddHours(12).AddMinutes(20), 120, "Gehen"),
                new(Midnight.AddHours(16), Midnight.AddHours(16).AddMinutes(10), 120, "Hofrunde"),
                new(Midnight.AddHours(17), Midnight.AddHours(17).AddMinutes(10), 120, "Aktivität"),
            ],
            new GarminRecordReader().ReadDetectedActivities(Stored(point)));
    }

    [Fact]
    public void Daily_vitals_include_extremes_and_stress_minutes()
    {
        var point = Assert.Single(Parse("daily-vitals", """
            {"data":[{"calendarDate":"2026-07-15","heartRate":{"minValue":48,"maxValue":160,"alertCount":0},
              "stress":{"maxLevel":97,"restDurationInMillis":27000000,"highStressDurationInMillis":1800000},
              "pulseOx":{"avgValue":95,"minValue":88},"bodyBattery":{"chargedValue":80}}]}
            """));

        Assert.Equal((48, 160, 0), (Value(point, "heart_rate_min"), Value(point, "heart_rate_max"), Value(point, "heart_rate_alerts")));
        Assert.Equal((450, 30), (Value(point, "stress_rest_minutes"), Value(point, "stress_high_minutes")));
        Assert.Equal((95, 88, 80), (Value(point, "spo2_day"), Value(point, "spo2_day_low"), Value(point, "body_battery_charged")));
    }

    [Fact]
    public void Training_has_speed_in_kilometres_per_hour_and_may_cost_body_battery()
    {
        var point = Assert.Single(Parse("exercise", """
            [{"activityId":1,"startTimeGMT":"2026-07-15 16:00:00","startTimeLocal":"2026-07-15 18:00:00",
              "averageSpeed":2.5,"avgPower":210,"differenceBodyBattery":-12,"activeLengths":0}]
            """));

        Assert.Equal((9, 210, -12), (Value(point, "exercise_speed"), Value(point, "exercise_power"), Value(point, "exercise_body_battery")));
        Assert.DoesNotContain(point.Values, v => v.MetricKey == "exercise_swim_lengths");
    }

    [Fact]
    public void Oxygen_uptake_prefers_the_precise_value_and_any_sport_names_the_day()
    {
        var points = Parse("max-metrics", """
            [{"generic":{"calendarDate":"2026-07-15","vo2MaxPreciseValue":47.3,"vo2MaxValue":47},"cycling":null},
             {"generic":null,"cycling":{"calendarDate":"2026-07-16","vo2MaxValue":51}}]
            """);

        Assert.Equal([new DateOnly(2026, 7, 15), new DateOnly(2026, 7, 16)], points.Select(p => p.Day));
        Assert.Equal((47.3, 51), (Value(points[0], "vo2_max_daily"), Value(points[1], "vo2_max_cycling")));
    }

    [Fact]
    public void Fitness_age_and_nutrition_bring_their_own_day()
    {
        var age = Assert.Single(Parse("fitness-age", """[{"fitnessAge":33.5,"lastUpdated":"2026-07-15T06:00:00.0"}]"""));
        var food = Assert.Single(Parse("nutrition-log", """{"mealDate":"2026-07-15","dailyNutritionContent":{"carbs":210,"protein":95.5,"fat":70}}"""));

        Assert.Equal((Midnight, 33.5), (age.LocalStart, Value(age, "fitness_age")));
        Assert.Equal((Midnight, 210, 95.5, 70), (food.LocalStart, Value(food, "nutrition_carbs"), Value(food, "nutrition_protein"), Value(food, "nutrition_fat")));
    }

    [Fact]
    public void Nutrients_are_summed_over_all_foods_and_portions()
    {
        var day = Assert.Single(Parse("nutrition-log", """
            {"mealDate":"2026-07-15","mealDetails":[
              {"loggedFoods":[{"servingQty":2,"nutritionContent":{"fiber":1.5,"sodium":100}},{"nutritionContent":{"fiber":4}}]},
              {"loggedFoods":[{"servingQty":0.5,"nutritionContent":{"fiber":2,"sodium":null}}]},{}]}
            """));

        Assert.Equal((8, 200, 2), (Value(day, "nutrition_fiber"), Value(day, "nutrition_sodium"), day.Values.Count));
    }

    [Fact]
    public void Health_snapshot_has_one_value_per_measurement()
    {
        var snapshot = Assert.Single(Parse("wellness-activity", """
            [{"startTimestampGMT":{"date":"2026-07-15T06:00:00.0"},"startTimestampLocal":{"date":"2026-07-15T08:00:00.0"},
              "summaryTypeDataList":[{"summaryType":"WRIST_HEART_RATE","avgValue":58},{"summaryType":"RMSSD_HRV","avgValue":44},{"summaryType":"STRESS","avgValue":-1}]}]
            """));

        Assert.Equal(Midnight.AddHours(8), snapshot.LocalStart);
        Assert.Equal([("snapshot_heart_rate", 58), ("snapshot_hrv", 44)], snapshot.Values.Select(v => (v.MetricKey, v.Value)));
    }

    [Fact]
    public void Day_details_add_sitting_time_and_body_battery_at_waking()
    {
        const string Day = """{"calendarDate":"2026-07-15","sedentarySeconds":36000,"activeSeconds":5400,"bodyBatteryAtWakeTime":82,"bodyBatteryDuringSleep":0}""";

        var movement = Assert.Single(Parse("daily-movement", Day));
        var recovery = Assert.Single(Parse("daily-recovery", Day));

        Assert.Equal((600, 90), (Value(movement, "sedentary_minutes"), Value(movement, "active_time")));
        Assert.Equal((82, 0), (Value(recovery, "body_battery_wake"), Value(recovery, "body_battery_sleep")));
    }

    [Theory]
    [InlineData("500")]
    [InlineData("30000")]
    public void Sleep_need_is_in_minutes_whatever_garmin_sends(string need)
    {
        var night = Assert.Single(Parse("sleep", $$$"""
            [{"sleepStartTimestampGMT":1784062800000,"sleepEndTimestampGMT":1784091600000,"sleepNeed":{"actual":{{{need}}}}}]
            """));

        Assert.Equal(500, Value(night, "sleep_need"));
    }

    [Fact]
    public void Training_details_allow_frost_and_places_below_sea_level()
    {
        var training = Assert.Single(Parse("exercise", """
            [{"activityId":1,"startTimeGMT":"2026-07-15 16:00:00","minTemperature":-4,"minElevation":-2,"intensityFactor":0.8,"hrTimeInZone_2":1200,
              "getlactateThresholdSpeed":0.3,"maxDepth":1850}]
            """));

        Assert.Equal((-4, -2), (Value(training, "exercise_temperature_min"), Value(training, "exercise_altitude_min")));
        Assert.Equal((80, 20), (Value(training, "exercise_intensity_factor"), Value(training, "exercise_zone_2")));
        Assert.Equal(10.8, Value(training, "lactate_threshold_speed"), 9);
        Assert.Equal(18.5, Value(training, "dive_depth_max"), 9);
    }

    [Fact]
    public void Shared_metrics_mean_the_same_for_both_sources()
    {
        var google = GoogleDataTypeCatalog.All.SelectMany(t => t.ToDomain().Metrics).ToDictionary(m => m.Key);
        var shared = GarminDataTypeCatalog.All.SelectMany(t => t.ToDomain().Metrics).Where(m => google.ContainsKey(m.Key)).ToList();

        Assert.True(shared.Count > 20);
        Assert.Equal(shared.Select(m => google[m.Key]), shared);
    }

    [Fact]
    public void Catalog_uses_every_metric_key_once()
    {
        var keys = GarminDataTypeCatalog.All.SelectMany(t => t.Metrics).Select(m => m.Metric.Key).ToList();

        Assert.Equal(keys.Distinct(), keys);
    }

    private static TimeZoneInfo.TransitionTime LastSunday(int month, int hour) =>
        TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, hour, 0, 0), month, 5, DayOfWeek.Sunday);

    private static string Night(string calendarDate) => $$"""
        [{"calendarDate":"{{calendarDate}}","sleepTimeSeconds":27000,"deepSleepSeconds":3600,"sleepScores":{ "overall": { "value": 81 } },
          "sleepStartTimestampGMT":1784062800000,"sleepStartTimestampLocal":1784070000000,
          "sleepEndTimestampGMT":1784091600000,"sleepEndTimestampLocal":1784098800000,
          "dailyNapDTOS":[{"calendarDate":"{{calendarDate}}","napTimeSec":1800,
            "napStartTimestampGMT":"2026-07-15T12:00:00.0","napEndTimestampGMT":"2026-07-15T12:30:00.0",
            "napStartTimeOffset":120,"napEndTimeOffset":120}]}]
        """;

    private static double Value(DataPoint point, string key) => point.Values.Single(v => v.MetricKey == key).Value;

    private static StoredRecord Stored(DataPoint point) =>
        new(point.Name, point.LocalStart, point.LocalEnd, point.OffsetMinutes, point.Json!, point.HasTrack);

    private static List<DataPoint> Parse(string typeId, string json)
    {
        using var document = JsonDocument.Parse(json);
        var type = GarminDataTypeCatalog.All.Single(t => t.Id == typeId);
        return [.. type.Read(type, document.RootElement, Berlin)];
    }
}
