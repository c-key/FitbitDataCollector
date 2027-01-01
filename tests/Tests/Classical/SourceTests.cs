using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Dieselbe Messreihe aus mehreren Quellen.</summary>
public sealed class SourceTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 7, 1);
    private static readonly Metric Weight = new("weight", "Gewicht", "kg", Aggregation.Average);
    private static readonly DataType Fetched = new("weight", "Körper", 30, [Weight]);
    private static readonly SourceCatalog Account = new("Garmin", [Fetched]);
    private static readonly SourceCatalog Scale = new("openScale", [new DataType("openscale-body", "Körper", 1, [Weight, new Metric("body_fat", "Körperfett", "%", Aggregation.Average)])]);

    private readonly TemporaryDirectory _directory = new();

    private string DatabasePath => Path.Combine(_directory.Path, "test.db");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Sources_do_not_replace_each_other_and_the_account_comes_first()
    {
        using var database = Open();
        var archive = new SqliteHealthArchive(database);
        var queries = new SqliteHealthQueries(database);

        archive.ReplaceImport("openScale", [Point(0, "weight", 80)]);
        Assert.Equal(80, Assert.Single(queries.GetMetrics()).LastDayValue);
        archive.ReplaceDays(Fetched, [Point(0, "weight", 81)]);

        Assert.Equal(("Garmin", 81), queries.GetMetrics().Select(m => (m.Source, m.LastDayValue)).Single());
        Assert.Equal([("Garmin", false), ("openScale", true)], queries.GetSources().Select(s => (s.Source, s.IsImported)));
        archive.PreferSource("weight", "openScale");
        Assert.Equal(("openScale", 80), queries.GetMetrics().Select(m => (m.Source, m.LastDayValue)).Single());
        Assert.Equal([80], queries.Export("weight", new DayRange(Day, Day.AddDays(1))).Select(r => r.Value));
    }

    [Fact]
    public void Importing_again_replaces_only_the_time_range_of_the_file()
    {
        using var database = Open();
        var archive = new SqliteHealthArchive(database);
        archive.ReplaceImport("openScale", [Point(0, "weight", 80), Point(1, "weight", 81), Point(2, "weight", 82), Point(2, "body_fat", 20)]);

        // Der zweite Tag fehlt jetzt, weil die Person ihn in der App gelöscht hat.
        archive.ReplaceImport("openScale", [Point(1, "weight", 79), Point(3, "weight", 78)]);

        var queries = new SqliteHealthQueries(database);
        Assert.Equal([80, 79, 78], queries.GetSeries("weight", Day.ToDateTime(default), Day.AddDays(9).ToDateTime(default), 100)!.Points.Select(p => p.Value));
        Assert.Equal([80, 79, 78], queries.Export("weight", new DayRange(Day, Day.AddDays(9))).Select(r => r.Value));
        Assert.Equal(20, queries.GetMetrics().Single(m => m.Metric.Key == "body_fat").LastDayValue);
    }

    [Fact]
    public void Older_databases_keep_their_values_and_get_the_source_of_the_account()
    {
        using (var database = Open())
        {
            new SqliteHealthArchive(database).ReplaceDays(Fetched, [Point(0, "weight", 81)]);
            new SqliteHealthArchive(database).SaveProgress("weight", new SyncProgress(Day, Day));
        }

        // Zurück auf Schema 3: eine Zeile je Schlüssel, keine Quelle.
        Execute(
            """
            PRAGMA foreign_keys = OFF;
            DROP VIEW v_daily; DROP VIEW v_sample; DROP VIEW v_metric; DROP TABLE preference; DROP TABLE setting;
            DELETE FROM metric WHERE imported = 1;
            CREATE TABLE old (id INTEGER PRIMARY KEY, key TEXT NOT NULL UNIQUE, data_type TEXT NOT NULL, label TEXT NOT NULL,
                unit TEXT NOT NULL, aggregation TEXT NOT NULL, group_name TEXT NOT NULL) STRICT;
            INSERT INTO old SELECT id, key, data_type, label, unit, aggregation, group_name FROM metric;
            DROP TABLE metric;
            ALTER TABLE old RENAME TO metric;
            CREATE VIEW v_sample AS SELECT 1 AS x;
            CREATE VIEW v_daily AS SELECT 1 AS x;
            PRAGMA user_version = 3;
            """);

        using var upgraded = Open();

        Assert.Equal(("Garmin", 81), new SqliteHealthQueries(upgraded).GetMetrics().Select(m => (m.Source, m.LastDayValue)).Single());
        Assert.NotNull(new SqliteHealthArchive(upgraded).GetProgress("weight"));
        new SqliteHealthArchive(upgraded).ReplaceDays(Fetched, [Point(0, "weight", 82)]);
        Assert.Equal([82], new SqliteHealthQueries(upgraded).Export("weight", new DayRange(Day, Day.AddDays(1))).Select(r => r.Value));
        Assert.Equal("Garmin|82", Execute("SELECT source || '|' || CAST(value AS INTEGER) FROM v_daily"));
        Assert.Null(Execute("PRAGMA foreign_key_check"));
    }

    private HealthDatabase Open() => new(DatabasePath, Account, Scale);

    private object? Execute(string sql)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Nur feste Texte aus diesem Test.
        command.CommandText = sql;
#pragma warning restore CA2100
        return command.ExecuteScalar();
    }

    private static DataPoint Point(int day, string metric, double value)
    {
        var time = Day.AddDays(day).ToDateTime(new TimeOnly(7, 30));
        return new DataPoint(time, time, time, 120, null, [new MetricValue(metric, value)], null);
    }
}
