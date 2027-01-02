using System.Globalization;
using System.Text.Json;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Google;

/// <summary>
/// Erfundene Daten zum Ausprobieren ohne Google-Konto. Schlaf und Training laufen als Google-JSON durch den echten Parser.
/// Gleiche Person und gleicher Tag ergeben immer gleiche Werte.
/// </summary>
public sealed class DemoHealthSource(TimeProvider time, int person) : IHealthSource, ITrackSource
{
    private const int OffsetMinutes = 60;

    private static readonly string[] Supported =
    [
        "daily-resting-heart-rate", "daily-heart-rate-variability", "daily-oxygen-saturation", "daily-respiratory-rate",
        "total-calories", "sleep", "exercise", "weight", "steps", "distance", "active-zone-minutes", "heart-rate",
        "time-in-heart-rate-zone", "heart-rate-variability", "oxygen-saturation",
        "electrocardiogram", "irregular-rhythm-notification",
    ];

    public IReadOnlyList<DataType> DataTypes { get; } = [.. GoogleDataTypeCatalog.All.Select(t => t.ToDomain())];

    public Task<IReadOnlyList<DataType>> GetGrantedTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<DataType>>([.. DataTypes.Where(t => Supported.Contains(t.Id))]);

    public Task<bool> IsGrantedAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    /// <summary>Ein erfundener Rundkurs im Atlantik.</summary>
    public Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken)
    {
        var day = DateOnly.ParseExact(exerciseName[^8..], "yyyyMMdd", CultureInfo.InvariantCulture);
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(18, 0)), TimeSpan.FromMinutes(OffsetMinutes));
        var meters = DemoDistance(DemoLoad(day, person));
        var track = Enumerable.Range(0, 541).Select(i =>
        {
            var share = i / 540.0;
            var angle = share * 2 * Math.PI;
            var radius = 0.009 * (1 + (0.3 * Math.Cos(2 * angle)) + (0.2 * Math.Sin(3 * angle)));
            return new TrackPoint(
                start.AddSeconds(5 * i),
                30 + (radius * Math.Sin(angle)),
                -40 + (radius * Math.Cos(angle)),
                120 + (35 * Math.Sin(angle - 1)) + (8 * Math.Sin(5 * angle)),
                Math.Round(Math.Min(145, 95 + i) + (12 * Math.Sin(angle - 0.5))),
                share * meters);
        });
        return Task.FromResult<string?>(TcxDocument.Write([.. track], "Running"));
    }

    public Task<IReadOnlyList<DataPoint>> FetchAsync(DataType type, DayRange range, CancellationToken cancellationToken)
    {
        var now = time.GetLocalNow().DateTime;
        var points = new List<DataPoint>();
        for (var day = range.Start; day < range.End; day = day.AddDays(1))
        {
            points.AddRange(CreateDay(type.Id, day, person).Where(p => p.LocalEnd <= now));
        }

        return Task.FromResult<IReadOnlyList<DataPoint>>(points);
    }

#pragma warning disable CA5394 // Erfundene Messwerte, keine Kryptografie.
    private static IEnumerable<DataPoint> CreateDay(string typeId, DateOnly day, int person)
    {
        // Eigener Startwert je Tag, damit alle Datentypen dieselbe „Tagesform“ sehen.
        var load = DemoLoad(day, person);
        var season = Math.Sin(day.DayOfYear / 365.0 * 2 * Math.PI);
        var active = day.DayOfWeek is DayOfWeek.Tuesday or DayOfWeek.Thursday or DayOfWeek.Sunday;
        var start = day.ToDateTime(TimeOnly.MinValue);
        var noise = new Random(Seed(typeId, day, person));

        return typeId switch
        {
            "daily-resting-heart-rate" => [Single(("resting_heart_rate", Math.Round(56 + (5 * person) + (3 * season) + (4 * load))))],
            "daily-heart-rate-variability" => [Single(("hrv_daily", 48 - (5 * season) - (12 * load)), ("hrv_deep_sleep", 52 - (14 * load)))],
            "daily-oxygen-saturation" => [Single(("spo2_daily", 96.5 - load), ("spo2_daily_low", 93.5 - (2 * load)))],
            "daily-respiratory-rate" => [Single(("respiratory_rate", 14 + (1.5 * load)))],
            "total-calories" => [Single(("calories_total", Math.Round(2100 + (active ? 500 : 0) + (300 * load))))],
            "weight" => day.DayNumber % 3 == 0 ? [At(start.AddHours(7), 0, ("weight", 78 - (12 * person) + (2 * season) + (0.6 * load)))] : [],
            "sleep" => [CreateSleep(start, load)],
            "time-in-heart-rate-zone" => [Single(
                ("zone_light", Math.Round(140 + (80 * load))), ("zone_moderate", active ? Math.Round(25 + (15 * load)) : 0),
                ("zone_vigorous", active ? Math.Round(20 - (8 * load)) : 0), ("zone_peak", active ? Math.Round(6 * load) : 0))],
            "heart-rate-variability" or "oxygen-saturation" =>
                Enumerable.Range(0, 72).Select(i => CreateNightValue(typeId, start.AddMinutes((5 * i) + 1), i, load, noise)),
            "exercise" => active ? [CreateExercise(start, load)] : [],
            "electrocardiogram" => day.DayNumber % 7 == 0 ? [CreateElectrocardiogram(start, load, noise)] : [],
            "irregular-rhythm-notification" => day.DayNumber % 14 == 0 ? [CreateRhythmNotification(start, noise)] : [],
            _ => Enumerable.Range(0, 1440).SelectMany(minute => CreateMinute(typeId, start, minute, active, noise)),
        };

        DataPoint Single(params (string Key, double Value)[] values) => At(start, 1440, values);
    }

    private static double DemoLoad(DateOnly day, int person) => new Random(Seed("", day, person)).NextDouble();

    private static IEnumerable<DataPoint> CreateMinute(string typeId, DateTime start, int minute, bool active, Random noise)
    {
        var hour = minute / 60.0;
        var exercising = active && hour is >= 18 and < 18.75;
        var awake = hour is >= 6.5 and < 23;
        var walking = awake && !exercising && Math.Sin((minute * 0.045) + start.Day) > 0.82;
        var steps = exercising ? 155 + noise.Next(20) : walking ? 60 + noise.Next(50) : 0;
        var time = start.AddMinutes(minute);
        switch (typeId)
        {
            case "heart-rate":
                var level = exercising ? 145 + (12 * Math.Sin(minute * 0.4)) : walking ? 98 : awake ? 74 + (6 * Math.Sin(hour)) : 55;
                yield return At(time, 0, ("heart_rate", Math.Round(level + (noise.NextDouble() * 7))));
                break;
            case "steps" when steps > 0:
                yield return At(time, 1, ("steps", steps));
                break;
            case "distance" when steps > 0:
                yield return At(time, 1, ("distance", steps * 0.00075));
                break;
            case "active-zone-minutes" when exercising:
                yield return At(time, 1, ("active_zone_minutes", 2), (minute % 3 == 0 ? "active_zone_minutes_peak" : "active_zone_minutes_cardio", 2));
                break;
        }
    }

    private static DataPoint CreateNightValue(string typeId, DateTime time, int index, double load, Random noise)
    {
        var wave = Math.Sin(index * 0.2);
        return typeId == "oxygen-saturation"
            ? At(time, 0, ("spo2", Math.Round(96.5 - load + wave + noise.NextDouble(), 1)))
            : At(time, 0, ("hrv", Math.Round(48 - (12 * load) + (9 * wave) + (6 * noise.NextDouble()), 1)));
    }

    /// <summary>30 Sekunden mit erfundenen Herzschlägen: je eine Glockenkurve für P, Q, R, S und T.</summary>
    private static DataPoint CreateElectrocardiogram(DateTime day, double load, Random noise)
    {
        const int Hertz = 250;
        const int Divisor = 10_000;
        (double Position, double Width, double Height)[] waves = [(-0.17, 0.025, 0.12), (-0.03, 0.009, -0.1), (0, 0.011, 1.1), (0.032, 0.01, -0.22), (0.27, 0.05, 0.28)];
        var heartRate = Math.Round(60 + (12 * load));
        var beats = new List<double>();
        for (var beat = 0.3; beat < 31; beat += (60 / heartRate) + (0.04 * (noise.NextDouble() - 0.5)))
        {
            beats.Add(beat);
        }

        var samples = Enumerable.Range(0, 30 * Hertz).Select(i =>
        {
            var second = (double)i / Hertz;
            var millivolts = (0.05 * Math.Sin(second * 1.3)) + (0.015 * (noise.NextDouble() - 0.5))
                + beats.Where(b => Math.Abs(b - second) < 0.6)
                    .Sum(b => waves.Sum(w => w.Height * Math.Exp(-Math.Pow((second - b - w.Position) / w.Width, 2) / 2)));
            return (int)Math.Round(millivolts * Divisor);
        });
        var start = Utc(day.AddHours(8));
        return Parse("electrocardiogram", new
        {
            name = $"users/me/dataTypes/electrocardiogram/dataPoints/demo-{day:yyyyMMdd}",
            electrocardiogram = new
            {
                interval = new { startTime = start, startUtcOffset = "3600s", endTime = start, endUtcOffset = "3600s" },
                resultClassification = "NORMAL_SINUS_RHYTHM",
                beatsPerMinuteAvg = Int64(heartRate),
                samplingFrequencyHertz = Hertz,
                millivoltsScalingFactor = Divisor,
                leadNumber = 1,
                waveformSamples = samples,
                medicalDeviceInfo = new { deviceModel = "Erfundene Uhr" },
            },
        });
    }

    private static DataPoint CreateRhythmNotification(DateTime day, Random noise)
    {
        var start = day.AddHours(2);
        return Parse("irregular-rhythm-notification", new
        {
            name = $"users/me/dataTypes/irregular-rhythm-notification/dataPoints/demo-{day:yyyyMMdd}",
            irregularRhythmNotification = new
            {
                interval = new { startTime = Utc(start), startUtcOffset = "3600s", endTime = Utc(start.AddMinutes(75)), endUtcOffset = "3600s" },
                alertWindows = Enumerable.Range(0, 5).Select(i => new
                {
                    startTime = Utc(start.AddMinutes(15 * i)),
                    startUtcOffset = "3600s",
                    endTime = Utc(start.AddMinutes(15 * (i + 1))),
                    endUtcOffset = "3600s",
                    positive = true,
                    heartBeats = Enumerable.Range(0, 20).Select(_ => new { beatsPerMinute = noise.Next(55, 125) }),
                }),
                medicalDeviceInfo = new { deviceModel = "Erfundene Uhr" },
            },
        });
    }
#pragma warning restore CA5394

    private static DataPoint CreateSleep(DateTime day, double load)
    {
        var start = day.AddHours(-1).AddMinutes(Math.Round(50 * load));
        string[] cycle = ["LIGHT", "DEEP", "LIGHT", "REM", "AWAKE"];
        double[] minutes = [28, 24 - (8 * load), 22, 18 + (6 * load), 3];
        var stages = new List<object>();
        var totals = cycle.Distinct().ToDictionary(t => t, _ => 0.0);
        var position = start;
        for (var i = 0; i < 25; i++)
        {
            var length = Math.Round(minutes[i % 5]);
            totals[cycle[i % 5]] += length;
            stages.Add(new { type = cycle[i % 5], startTime = Utc(position), startUtcOffset = "3600s", endTime = Utc(position.AddMinutes(length)), endUtcOffset = "3600s" });
            position = position.AddMinutes(length);
        }

        return Parse("sleep", new
        {
            sleep = new
            {
                interval = new { startTime = Utc(start), startUtcOffset = "3600s", endTime = Utc(position), endUtcOffset = "3600s" },
                type = "STAGES",
                stages,
                metadata = new { nap = false, mainSleep = true },
                summary = new
                {
                    minutesAsleep = Int64(totals.Where(t => t.Key != "AWAKE").Sum(t => t.Value)),
                    minutesAwake = Int64(totals["AWAKE"]),
                    stagesSummary = totals.Select(t => new { type = t.Key, minutes = Int64(t.Value) }),
                },
            },
        });
    }

    private static double DemoDistance(double load) => 6800 + (1000 * load);

    private static DataPoint CreateExercise(DateTime day, double load)
    {
        var start = day.AddHours(18);
        return Parse("exercise", new
        {
            dataPointName = $"users/me/dataTypes/exercise/dataPoints/demo-{day:yyyyMMdd}",
            exercise = new
            {
                interval = new { startTime = Utc(start), startUtcOffset = "3600s", endTime = Utc(start.AddMinutes(45)), endUtcOffset = "3600s" },
                exerciseType = "RUNNING",
                displayName = "Laufen",
                activeDuration = "2700s",
                exerciseMetadata = new { hasGps = true },
                metricsSummary = new
                {
                    caloriesKcal = Math.Round(430 + (60 * load)),
                    distanceMillimeters = Math.Round(1000 * DemoDistance(load)),
                    averageHeartRateBeatsPerMinute = Int64(146 + (6 * load)),
                },
            },
        });
    }

    private static DataPoint Parse(string typeId, object point) =>
        DataPointParser.Parse(GoogleDataTypeCatalog.All.Single(t => t.Id == typeId), JsonSerializer.SerializeToElement(point), TimeZoneInfo.Utc)
        ?? throw new InvalidOperationException($"Demodaten für {typeId} sind unvollständig.");

    private static DataPoint At(DateTime start, int minutes, params (string Key, double Value)[] values) =>
        new(start, start, start.AddMinutes(minutes), OffsetMinutes, null, [.. values.Select(v => new MetricValue(v.Key, v.Value))], null);

    private static string Utc(DateTime local) =>
        local.AddMinutes(-OffsetMinutes).ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

    private static string Int64(double value) => ((long)Math.Round(value)).ToString(CultureInfo.InvariantCulture);

    /// <summary>Verstreut aufeinanderfolgende Tage, denn Random liefert für benachbarte Startwerte ähnliche Zahlen.</summary>
    private static int Seed(string text, DateOnly day, int person) =>
        text.Aggregate(unchecked((day.DayNumber + (person * 1_000_003)) * (int)2_654_435_761), (hash, c) => unchecked((hash * 31) + c));
}
