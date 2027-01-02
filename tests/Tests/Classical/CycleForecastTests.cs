using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Tests.Classical;

public sealed class CycleForecastTests : IDisposable
{
    private static readonly DateOnly Start = new(2026, 1, 1);

    private static readonly string[] Entered =
    [
        CycleKeys.Length, CycleKeys.Bleeding, CycleKeys.ConfirmedOvulation, CycleKeys.Temperature, CycleKeys.Mucus,
    ];

    private static readonly SourceCatalog Catalog = new("App",
    [
        new DataType("app", CycleMetrics.Group, 1,
            [.. Entered.Select(key => new Metric(key, key, "", Aggregation.Average)), CycleMetrics.BleedingLength, CycleMetrics.Ovulation]),
    ]);

    private readonly TemporaryDirectory _directory = new();
    private readonly HealthDatabase _database;
    private readonly SqliteHealthArchive _archive;
    private readonly SqliteSettingsStore _settings;
    private readonly CycleOutlook _outlook;

    public CycleForecastTests()
    {
        _database = new HealthDatabase(Path.Combine(_directory.Path, "test.db"), new SourceCatalog("Google", []), Catalog);
        _archive = new SqliteHealthArchive(_database);
        _settings = new SqliteSettingsStore(_database);
        _outlook = new CycleOutlook(new SqliteHealthQueries(_database), _settings);
    }

    public void Dispose()
    {
        _database.Dispose();
        _directory.Dispose();
    }

    [Theory]
    [InlineData("28 29", PeriodMethod.Average, 29)]
    [InlineData("28 29", PeriodMethod.LatestAverage, 28)]
    [InlineData("50 28 28 28 28 28", PeriodMethod.Average, 32)]
    [InlineData("50 28 28 28 28 28", PeriodMethod.LatestAverage, 28)]
    public void Expected_length_follows_the_app(string lengths, PeriodMethod method, int expected) =>
        Assert.Equal(expected, CycleForecast.ExpectedLength(method, Numbers(lengths)));

    [Theory]
    [InlineData("28 28", null)]
    [InlineData("28 28 28", 1)]
    [InlineData("25 28 31", 2)]
    public void Margin_grows_with_the_deviation(string lengths, int? expected) =>
        Assert.Equal(expected, CycleForecast.Margin(CycleStatistics.From(Numbers(lengths))!));

    [Theory]
    [InlineData(FertileMethod.Ogino, "28 34", 10, 23)]
    [InlineData(FertileMethod.Knaus, "28 34", 11, 21)]
    [InlineData(FertileMethod.Ogino, "15 15", 1, 4)]
    [InlineData(FertileMethod.Ogino, "60 28 28 28 28 28 28 28 28 28 28 28 28", 10, 17)]
    [InlineData(FertileMethod.StandardDays, "26 32", 8, 19)]
    [InlineData(FertileMethod.StandardDays, "25 32", null, null)]
    [InlineData(FertileMethod.StandardDays, "26 33", null, null)]
    [InlineData(FertileMethod.Days11To20, "40", 11, 20)]
    public void Fertile_days_follow_the_rule(FertileMethod method, string lengths, int? from, int? until) =>
        Assert.Equal(from is { } first ? new FertileDays(first, until) : null, CycleForecast.FindFertileDays(method, Numbers(lengths), []));

    [Theory]
    [InlineData("", null)]
    [InlineData("16", 6)]
    [InlineData("16 11", 4)]
    [InlineData("5", 1)]
    [InlineData("16 16 16 16 16 16 16 16 16 16 16", 6)]
    [InlineData("16 16 16 16 16 16 16 16 16 16 16 16", 9)]
    [InlineData("9 16 16 16 16 16 16 16 16 16 16 16 16", 9)]
    public void Minus_eight_rule_extends_the_start_only_after_twelve_cycles(string rises, int? expected) =>
        Assert.Equal(
            expected is { } day ? new FertileDays(day, null) : null,
            CycleForecast.FindFertileDays(FertileMethod.Symptothermal, [28], Numbers(rises)));

    [Fact]
    public void Statistics_use_the_sample_deviation()
    {
        Assert.Null(CycleStatistics.From([]));
        Assert.Equal(new CycleStatistics(1, 28, 28, 28, null), CycleStatistics.From(Numbers("28")));
        Assert.Equal(new CycleStatistics(3, 28, 26, 30, 2), CycleStatistics.From(Numbers("26 28 30")));
    }

    [Fact]
    public void Three_cycles_are_expected_from_the_last_start()
    {
        Save([.. Cycles(28, 28, 28), .. Bleeding(0, 1, 2, 4, 5, 9), .. Bleeding(28, 29, 30)]);

        var outlook = _outlook.Get(Start.AddDays(90))!;

        Assert.Equal((4.5, null, 1), (outlook.AverageBleeding, outlook.AverageLutealDays, outlook.Margin));
        Assert.Equal([84, 112, 140], outlook.Expected.Select(Offset(c => c.Start)));
        Assert.Equal([112, 140, 168], outlook.Expected.Select(Offset(c => c.NextPeriod)));
        Assert.Equal((Start.AddDays(93), Start.AddDays(100)), (outlook.Expected[0].FertileFrom, outlook.Expected[0].FertileUntil));
        Assert.Null(outlook.Expected[0].Ovulation);
    }

    [Theory]
    [InlineData(OvulationMethod.FixedDays, 15)]
    [InlineData(OvulationMethod.ByCycleLength, 16)]
    [InlineData(OvulationMethod.PersonalAverage, 17)]
    public void Ovulation_is_expected_by_the_chosen_formula(OvulationMethod method, int cycleDay)
    {
        Save([.. Cycles(28, 28), Point(15, CycleKeys.ConfirmedOvulation, 16), Point(45, CycleKeys.ConfirmedOvulation, 18)]);
        _settings.Save(new PersonalSettings { OvulationMethod = method, LutealDays = 13 });

        Assert.Equal(Start.AddDays(56 + cycleDay - 1), _outlook.Get(Start.AddDays(60))!.Expected[0].Ovulation);
    }

    [Fact]
    public void Period_follows_the_entered_ovulation()
    {
        _settings.Save(new PersonalSettings { PeriodMethod = PeriodMethod.Ovulation });
        Save([.. Cycles(28, 30)]);
        Assert.Empty(_outlook.Get(Start.AddDays(60))!.Expected);

        // Zweite Hälfte 13 und 14 Tage, erste 15 und 16.
        List<DataPoint> both = [.. Cycles(28, 30), Point(15, CycleKeys.ConfirmedOvulation, 16), Point(44, CycleKeys.ConfirmedOvulation, 17)];
        Save(both);
        var outlook = _outlook.Get(Start.AddDays(60))!;
        Assert.Equal(13.5, outlook.AverageLutealDays);
        Assert.Equal(58 + 15 + 13, Offset(c => c.NextPeriod)(outlook.Expected[0]));

        Save([.. both, Point(58 + 19, CycleKeys.ConfirmedOvulation, 20)]);
        Assert.Equal(58 + 19 + 13, Offset(c => c.NextPeriod)(_outlook.Get(Start.AddDays(80))!.Expected[0]));
    }

    [Fact]
    public void Nothing_is_expected_when_entries_are_missing()
    {
        Assert.Null(_outlook.Get(Start));
        Save([.. Cycles(28)]);

        Assert.NotEmpty(_outlook.Get(Start.AddDays(28 + 99))!.Expected);
        Assert.Empty(_outlook.Get(Start.AddDays(28 + 100))!.Expected);
    }

    [Fact]
    public void Temperature_rises_set_the_start_of_the_fertile_days()
    {
        double[] temperatures = [36.4, 36.4, 36.4, 36.4, 36.4, 36.4, 36.4, 36.4, 36.4, 36.6, 36.6, 36.7];
        Save(
        [
            .. Cycles(28),
            .. temperatures.Select((t, i) => Point(i, CycleKeys.Temperature, t, hour: 7)),
            Point(8, CycleKeys.Mucus, 4), Point(9, CycleKeys.Mucus, 1), Point(10, CycleKeys.Mucus, 1), Point(11, CycleKeys.Mucus, 1),
        ]);
        _settings.Save(new PersonalSettings { FertileMethod = FertileMethod.Symptothermal });

        // Erste höhere Messung an Tag 10, also gilt Tag 2 als letzter unfruchtbarer.
        var first = _outlook.Get(Start.AddDays(30))!.Expected[0];
        Assert.Equal((Start.AddDays(28 + 2), null), (first.FertileFrom, first.FertileUntil));
    }

    [Fact]
    public void Bleeding_length_is_a_metric_and_ends_after_two_days_without_entry()
    {
        Save([.. Cycles(28, 28), .. Bleeding(0, 1, 2, 4, 7)]);
        var queries = new PersonalizedQueries(new SqliteHealthQueries(_database), _settings);

        Assert.Equal([(Start, 5)], queries.GetDays(CycleKeys.BleedingLength, new DayRange(Start, Start.AddDays(90))).Select(d => (d.Day, d.Value)));
        Assert.Contains(queries.GetMetrics(), m => m.Metric.Key == CycleKeys.BleedingLength);
    }

    [Fact]
    public void Entered_ovulation_replaces_the_calculated_one_of_its_cycle()
    {
        Save([.. Cycles(28, 28), .. Bleeding(0, 1), Point(15, CycleKeys.ConfirmedOvulation, 16)]);
        _settings.Save(new PersonalSettings { OvulationMethod = OvulationMethod.FixedDays, LutealDays = 14 });

        var history = _outlook.GetHistory();

        Assert.Equal([Start, Start.AddDays(1)], history.Bleeding);
        Assert.Equal([new(Start.AddDays(15), 16, true), new(Start.AddDays(28 + 13), 14, false)], history.Ovulations);
        Assert.Equal(15, _outlook.Get(Start.AddDays(60))!.AverageOvulationDay);
        Assert.Empty(history.Temperatures);
    }

    [Fact]
    public void Temperatures_are_split_by_cycle()
    {
        int[] measured = [0, 1, 5, 28, 29, 56, 57, 60];
        Save([.. Cycles(28, 28), .. measured.Select(d => Point(d, CycleKeys.Temperature, 36.5, hour: 7)), Point(15, CycleKeys.ConfirmedOvulation, 16)]);

        var curves = _outlook.GetHistory().Temperatures;

        // Der zweite Zyklus hat nur zwei Messungen, der dritte läuft noch.
        Assert.Equal([(Start.AddDays(56), null, null), (Start, 28, 16)], curves.Select(c => (c.Start, c.Length, c.OvulationDay)));
        Assert.Equal([1, 2, 5], curves[0].Values.Select(v => v.CycleDay));
    }

    private static Func<ExpectedCycle, int> Offset(Func<ExpectedCycle, DateOnly> select) => c => select(c).DayNumber - Start.DayNumber;

    private static List<int> Numbers(string text) => [.. text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)];

    private static IEnumerable<DataPoint> Cycles(params int[] lengths)
    {
        var offset = 0;
        foreach (var length in lengths)
        {
            yield return Point(offset, CycleKeys.Length, length);
            offset += length;
        }
    }

    private static IEnumerable<DataPoint> Bleeding(params int[] days) => days.Select(d => Point(d, CycleKeys.Bleeding, 1));

    private static DataPoint Point(int day, string metric, double value, int hour = 0)
    {
        var time = Start.AddDays(day).ToDateTime(new TimeOnly(hour, 0));
        return new(time, time, time, 60, null, [new MetricValue(metric, value)], null);
    }

    private void Save(IReadOnlyList<DataPoint> points) => _archive.ReplaceImport("App", points, []);
}
