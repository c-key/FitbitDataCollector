using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Tests.Classical;

public sealed class PersonalSettingsTests : IDisposable
{
    private static readonly DataType Body = new("body", "Körper", 1, [new Metric("bmi", "BMI", "kg/m²", Aggregation.Average)]);
    private static readonly DataType Cycle = new("cycle", "Zyklus", 1,
    [
        new Metric(CycleKeys.Length, "Zykluslänge", "Tage", Aggregation.Average),
        new Metric(CycleKeys.Ovulation, "Eisprung", "Tag", Aggregation.Average),
    ]);

    private readonly TemporaryDirectory _directory = new();
    private readonly HealthDatabase _database;
    private readonly SqliteHealthArchive _archive;
    private readonly SqliteSettingsStore _settings;
    private readonly PersonalizedQueries _queries;

    public PersonalSettingsTests()
    {
        _database = new HealthDatabase(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", []), new SourceCatalog("App", [Body, Cycle]));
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
    public void Bmi_scales_match_their_tables(BmiScale scale, int? age, double? low, double? lowWarning, double? highWarning, double? high) =>
        Assert.Equal(new Limits(low, lowWarning, highWarning, high), BodyMassIndex.LimitsFor(scale, age));

    [Theory]
    [InlineData(OvulationMethod.FixedDays, 28, 16)]
    [InlineData(OvulationMethod.ByCycleLength, 20, 12)]
    [InlineData(OvulationMethod.ByCycleLength, 21, 10)]
    [InlineData(OvulationMethod.ByCycleLength, 25, 13)]
    [InlineData(OvulationMethod.ByCycleLength, 30, 18)]
    [InlineData(OvulationMethod.ByCycleLength, 31, 18)]
    [InlineData(OvulationMethod.ByCycleLength, 8, null)]
    public void Ovulation_follows_the_chosen_method(OvulationMethod method, int length, int? expected) =>
        Assert.Equal(expected, OvulationCalculator.CycleDay(method, length, fixedLutealDays: 12));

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
        _archive.ReplaceImport("App", [Point(day, "bmi", 25)]);
        _settings.Save(new PersonalSettings { HeightCm = 196, BmiFormula = BmiFormula.Trefethen });

        // 1,3 / √1,96 = 0,92857
        Assert.Equal(23.214, Assert.Single(_queries.GetMetrics()).LastDayValue, 3);
        Assert.Equal(23.214, _queries.GetSeries("bmi", day.Date, day.Date.AddDays(1), 100)!.Points[0].Value, 3);
        Assert.Equal(23.214, _queries.Export("bmi", new DayRange(DateOnly.FromDateTime(day), DateOnly.FromDateTime(day).AddDays(1))).Single().Value, 3);
        Assert.Equal(25, Assert.Single(new SqliteHealthQueries(_database).GetMetrics()).LastDayValue);
    }

    [Fact]
    public void Ovulation_is_recomputed_from_the_cycles_only_when_wanted()
    {
        var start = new DateTime(2026, 6, 1);
        _archive.ReplaceImport("App", [Point(start, CycleKeys.Length, 28), Point(start.AddDays(13), CycleKeys.Ovulation, 14)]);
        var (from, to) = (start.AddDays(10), start.AddDays(20));

        Assert.Equal(start.AddDays(13), Assert.Single(_queries.GetSeries(CycleKeys.Ovulation, from, to, 100)!.Points).LocalTime);
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.ByCycleLength });

        Assert.Equal(new(start.AddDays(15), 16, 16, 16), Assert.Single(_queries.GetSeries(CycleKeys.Ovulation, from, to, 100)!.Points));
        Assert.Equal(16, Assert.Single(_queries.Export(CycleKeys.Ovulation, new DayRange(new(2026, 6, 1), new(2026, 7, 1)))).Value);
        Assert.Equal((new DateOnly(2026, 6, 16), 16), _queries.GetMetrics().Where(m => m.Metric.Key == CycleKeys.Ovulation).Select(m => (m.LastDay, (int)m.LastDayValue)).Single());
        Assert.Empty(_queries.GetSeries(CycleKeys.Ovulation, from, start.AddDays(15), 100)!.Points);
    }

    private static DataPoint Point(DateTime time, string metric, double value) => new(time, time, time, 120, null, [new MetricValue(metric, value)], null);
}
