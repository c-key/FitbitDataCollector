using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Tests.Classical;

public sealed class PersonalSettingsTests : IDisposable
{
    private static readonly DataType Body = new("body", "Körper", 1, [new Metric("weight", "Gewicht", "kg", Aggregation.Average), BodyMassIndex.Metric]);
    private static readonly DataType Cycle = new("cycle", "Zyklus", 1,
    [
        CycleMetrics.Length,
        CycleMetrics.Ovulation,
        new Metric(CycleKeys.ConfirmedOvulation, "Eisprung eingetragen", "Tag", Aggregation.Average),
        new Metric(CycleKeys.Temperature, "Temperatur", "°C", Aggregation.Average),
        new Metric(CycleKeys.Mucus, "Schleim", "von 4", Aggregation.Average),
    ]);

    private readonly TemporaryDirectory _directory = new();
    private readonly HealthDatabase _database;
    private readonly SqliteHealthArchive _archive;
    private readonly SqliteSettingsStore _settings;
    private readonly PersonalizedQueries _queries;

    public PersonalSettingsTests()
    {
        _database = new HealthDatabase(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", []), new SourceCatalog("App", [Body, Cycle]), new SourceCatalog("Zweite App", [Cycle]));
        _archive = new SqliteHealthArchive(_database);
        _settings = new SqliteSettingsStore(_database);
        _queries = new PersonalizedQueries(new SqliteHealthQueries(_database), _settings);
    }

    public void Dispose()
    {
        _database.Dispose();
        _directory.Dispose();
    }

    [Theory]
    [InlineData(BmiScale.Who, null, 18.5, null, 25.0, 30.0)]
    [InlineData(BmiScale.WhoAsia, null, 18.5, null, 23.0, 27.5)]
    [InlineData(BmiScale.DgeWomen, null, 19.0, null, 24.0, 30.0)]
    [InlineData(BmiScale.DgeMen, null, 20.0, null, 25.0, 30.0)]
    [InlineData(BmiScale.Age, 18, null, null, null, null)]
    [InlineData(BmiScale.Age, 24, null, 19.0, 24.0, null)]
    [InlineData(BmiScale.Age, 25, null, 20.0, 25.0, null)]
    [InlineData(BmiScale.Age, 44, null, 21.0, 26.0, null)]
    [InlineData(BmiScale.Age, 64, null, 23.0, 28.0, null)]
    [InlineData(BmiScale.Age, 65, null, 24.0, 29.0, null)]
    [InlineData(BmiScale.Age, 90, null, 24.0, 29.0, null)]
    [InlineData(BmiScale.WhoGirls, null, null, null, null, null)]
    [InlineData(BmiScale.WhoGirls, 4, null, null, null, null)]
    [InlineData(BmiScale.WhoGirls, 5, null, 13.8, 17.1, null)]
    [InlineData(BmiScale.WhoGirls, 18, null, 18.5, 25.0, null)]
    [InlineData(BmiScale.WhoBoys, 10, null, 14.9, 19.2, null)]
    [InlineData(BmiScale.WhoBoys, 19, 18.5, null, 25.0, 30.0)]
    [InlineData(BmiScale.IotfGirls, 1, null, null, null, null)]
    [InlineData(BmiScale.IotfGirls, 17, null, 18.24, 24.7, null)]
    [InlineData(BmiScale.IotfBoys, 2, null, 15.24, 18.36, null)]
    [InlineData(BmiScale.IotfBoys, 18, 18.5, null, 25.0, 30.0)]
    public void Bmi_scales_match_their_tables(BmiScale scale, int? age, double? low, double? lowWarning, double? highWarning, double? high) =>
        Assert.Equal(new Limits(low, lowWarning, highWarning, high), BodyMassIndex.LimitsFor(scale, age));

    [Fact]
    public void Weight_limits_follow_from_the_height()
    {
        var who = BodyMassIndex.LimitsFor(BmiScale.Who, null);

        Assert.Equal(new Limits(Low: 59.9, HighWarning: 81, High: 97.2), BodyMassIndex.ToWeight(who, BmiFormula.Classic, 180));
        // 1,96^2,5 / 1,3 = 4,1371
        Assert.Equal(103.4, BodyMassIndex.ToWeight(who, BmiFormula.Trefethen, 196).HighWarning);
    }

    [Theory]
    [InlineData(20, 12)]
    [InlineData(21, 10)]
    [InlineData(25, 13)]
    [InlineData(30, 18)]
    [InlineData(31, 18)]
    [InlineData(8, null)]
    public void Longer_cycles_have_a_longer_second_half(int length, int? expected) =>
        Assert.Equal(expected, OvulationCalculator.CycleDay(length, OvulationCalculator.LutealDaysFor(length)));

    [Theory]
    [InlineData("14", 28, null)]
    [InlineData("14 17", 28, 15)]
    [InlineData("99 10 10 10 10 11", 28, 10)]
    [InlineData("14 17", 14, null)]
    public void Personal_average_uses_the_last_five_entries(string earlier, int length, int? expected) =>
        Assert.Equal(expected, OvulationCalculator.AverageCycleDay(earlier.Split(' ').Select(double.Parse), length));

    [Fact]
    public void Settings_survive_saving()
    {
        var saved = new PersonalSettings
        {
            HeightCm = 181.5,
            BirthYear = 1980,
            BmiScale = BmiScale.Age,
            OvulationMethod = OvulationMethod.FixedDays,
            LutealDays = 12,
            WeightFromBmi = false,
            PeriodMethod = PeriodMethod.Ovulation,
            FertileMethod = FertileMethod.Knaus,
            HeartRateZones = [100, 120],
            Limits = new Dictionary<string, Limits> { ["weight"] = new(High: 90) },
        };

        Assert.Equivalent(new PersonalSettings(), _settings.Load(), strict: true);
        _settings.Save(saved);

        Assert.Equivalent(saved, _settings.Load(), strict: true);
    }

    [Fact]
    public void Bmi_is_converted_when_reading_and_stays_original_in_the_database()
    {
        var day = new DateTime(2026, 7, 1, 8, 0, 0);
        _archive.ReplaceImport("App", [Point(day, "bmi", 25)], []);
        _settings.Save(new PersonalSettings { HeightCm = 196, BmiFormula = BmiFormula.Trefethen });

        // 1,3 / √1,96 = 0,92857
        Assert.Equal(23.214, Assert.Single(_queries.GetMetrics()).LastDayValue, 3);
        Assert.Equal(23.214, _queries.GetSeries("bmi", day.Date, day.Date.AddDays(1), 100)!.Points[0].Value, 3);
        Assert.Equal(23.214, _queries.Export("bmi", new DayRange(DateOnly.FromDateTime(day), DateOnly.FromDateTime(day).AddDays(1))).Single().Value, 3);
        Assert.Equal(25, Assert.Single(new SqliteHealthQueries(_database).GetMetrics()).LastDayValue);
    }

    [Fact]
    public void Bmi_is_computed_from_the_weight_where_none_is_stored()
    {
        var day = new DateTime(2026, 7, 1, 8, 0, 0);
        _archive.ReplaceImport("App", [Point(day, "weight", 80), Point(day, "bmi", 25), Point(day.AddDays(1), "weight", 81)], []);
        Assert.Single(Bmi());

        _settings.Save(new PersonalSettings { HeightCm = 180 });
        Assert.Equal([(25, "App"), (25, "berechnet")], Bmi());
        Assert.Equal([(25, "App"), (25, "berechnet")], _queries.Export("bmi", July).Select(r => (r.Value, r.Source)));
        Assert.Equal([(25, "App")], _queries.GetDays("bmi", July, "App").Select(d => (d.Value, d.Source)));

        _settings.Save(new PersonalSettings { HeightCm = 196, BmiFormula = BmiFormula.Trefethen });
        Assert.Equal([23.214, 19.579], Bmi().Select(b => Math.Round(b.Value, 3)));
    }

    [Fact]
    public void Bmi_appears_after_the_weight_even_if_no_source_has_one()
    {
        _archive.ReplaceImport("App", [Point(new DateTime(2026, 7, 1, 8, 0, 0), "weight", 81)], []);
        _settings.Save(new PersonalSettings { HeightCm = 180 });

        Assert.Equal([("weight", "App"), ("bmi", "berechnet")], _queries.GetMetrics().Select(m => (m.Metric.Key, m.Source)));
    }

    [Fact]
    public void The_same_cycle_from_two_apps_counts_once()
    {
        var start = new DateTime(2026, 6, 1);
        _archive.ReplaceImport("App", [Point(start, CycleKeys.Length, 28), Point(start.AddDays(13), CycleKeys.Ovulation, 14)], []);
        _archive.ReplaceImport("Zweite App", [Point(start.AddDays(1), CycleKeys.Length, 27), Point(start.AddDays(28), CycleKeys.Length, 30)], []);
        var all = new DayRange(new(2026, 5, 1), new(2026, 9, 1));

        Assert.Equal([(28, "App"), (30, "Zweite App")], _queries.GetDays(CycleKeys.Length, all).Select(d => (d.Value, d.Source)));
        Assert.Equal([27, 30], _queries.GetDays(CycleKeys.Length, all, "Zweite App").Select(d => d.Value));
        Assert.Equal([14], _queries.GetDays(CycleKeys.Ovulation, all).Select(d => d.Value));
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.FixedDays, LutealDays = 14 });
        Assert.Equal([14, 16], _queries.GetDays(CycleKeys.Ovulation, all).Select(d => d.Value));
    }

    [Fact]
    public void Personal_average_looks_only_at_earlier_cycles()
    {
        var start = new DateTime(2026, 1, 1);
        _archive.ReplaceImport(
            "App",
            [
                .. Enumerable.Range(0, 4).Select(i => Point(start.AddDays(28 * i), CycleKeys.Length, 28)),
                Point(start.AddDays(14), CycleKeys.ConfirmedOvulation, 15),
                Point(start.AddDays(28 + 17), CycleKeys.ConfirmedOvulation, 18),
                Point(start.AddDays(56 + 20), CycleKeys.ConfirmedOvulation, 21),
            ],
            []);
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.PersonalAverage });

        Assert.Equal([16, 18], _queries.GetDays(CycleKeys.Ovulation, new DayRange(new(2026, 1, 1), new(2027, 1, 1))).Select(d => d.Value));
    }

    [Fact]
    public void Symptothermal_method_reads_the_stored_signs()
    {
        var start = new DateTime(2026, 6, 1);
        double[] temperatures = [36.4, 36.4, 36.4, 36.4, 36.4, 36.4, 36.6, 36.6, 36.7];
        double[] mucus = [0, 0, 0, 0, 0, 4, 1, 1, 1];
        _archive.ReplaceImport(
            "App",
            [
                Point(start, CycleKeys.Length, 28),
                .. temperatures.Select((t, i) => Point(start.AddDays(i).AddHours(7), CycleKeys.Temperature, t)),
                .. mucus.Select((m, i) => Point(start.AddDays(i), CycleKeys.Mucus, m)),
            ],
            []);
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.Symptothermal });

        Assert.Equal((new DateOnly(2026, 6, 6), 6), _queries.GetDays(CycleKeys.Ovulation, new DayRange(new(2026, 6, 1), new(2026, 7, 1))).Select(d => (d.Day, d.Value)).Single());
    }

    [Fact]
    public void Ovulation_is_recomputed_from_the_cycles_only_when_wanted()
    {
        var start = new DateTime(2026, 6, 1);
        _archive.ReplaceImport("App", [Point(start, CycleKeys.Length, 28), Point(start.AddDays(13), CycleKeys.Ovulation, 14)], []);
        var (from, to) = (start.AddDays(10), start.AddDays(20));

        Assert.Equal(start.AddDays(13), Assert.Single(_queries.GetSeries(CycleKeys.Ovulation, from, to, 100)!.Points).LocalTime);
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.ByCycleLength });

        Assert.Equal(new(start.AddDays(15), 16, 16, 16, "App"), Assert.Single(_queries.GetSeries(CycleKeys.Ovulation, from, to, 100)!.Points));
        Assert.Equal(16, Assert.Single(_queries.Export(CycleKeys.Ovulation, new DayRange(new(2026, 6, 1), new(2026, 7, 1)))).Value);
        Assert.Equal((new DateOnly(2026, 6, 16), 16), _queries.GetMetrics().Where(m => m.Metric.Key == CycleKeys.Ovulation).Select(m => (m.LastDay, (int)m.LastDayValue)).Single());
        Assert.Empty(_queries.GetSeries(CycleKeys.Ovulation, from, start.AddDays(15), 100)!.Points);
    }

    private static DayRange July => new(new(2026, 7, 1), new(2026, 8, 1));

    private List<(double Value, string Source)> Bmi() =>
        [.. _queries.GetSeries("bmi", July.Start.ToDateTime(default), July.End.ToDateTime(default), 100)!.Points.Select(p => (Math.Round(p.Value, 6), p.Source))];

    private static DataPoint Point(DateTime time, string metric, double value) => new(time, time, time, 120, null, [new MetricValue(metric, value)], null);
}
