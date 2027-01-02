using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Sqlite;
using HealthDataCollector.Web;
using Microsoft.Data.Sqlite;

namespace HealthDataCollector.Tests.Web;

public class DatabaseStorageTests
{
    private const long Megabyte = 1024 * 1024;

    private static readonly DataType Steps = new("steps", "Aktivität", 7, [new Metric("steps", "Schritte", "", Aggregation.Sum)]);
    private static readonly DataType Sleep = new("sleep", "Schlaf", 30, []);
    private static readonly DateTime Day = new(2026, 6, 15);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Inspection_counts_days_values_and_sessions()
    {
        using var directory = new TemporaryDirectory();
        using var database = Fill(directory);

        var state = new DatabaseMaintenance(database).Inspect();

        var steps = Assert.Single(state.Metrics);
        Assert.Equal((new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 24)), (steps.FirstDay, steps.LastDay));
        Assert.Equal((2, 4000), (steps.Days, steps.Values));
        Assert.Equal(1, state.Sessions);
        Assert.Equal(0, state.UnusedBytes);
        Assert.True(state.Bytes > 0);
    }

    [Fact]
    public void Compacting_frees_what_the_check_measured_and_keeps_the_data()
    {
        using var directory = new TemporaryDirectory();
        using var database = Fill(directory);
        using (var connection = new SqliteConnection($"Data Source={directory.Path}/health.db;Pooling=False"))
        {
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "DELETE FROM sample WHERE local_ts > (SELECT min(local_ts) + 100 FROM sample)";
            command.ExecuteNonQuery();
        }

        var maintenance = new DatabaseMaintenance(database);
        var before = maintenance.Inspect();
        var check = maintenance.Check(Path.Combine(directory.Path, "probe.tmp"));
        maintenance.Compact();
        var after = maintenance.Inspect();

        Assert.True(before.UnusedBytes > 0);
        Assert.Null(check.Problem);
        Assert.Equal(before.Bytes, check.Bytes);
        Assert.Equal(check.CompactBytes, after.Bytes);
        Assert.True(after.Bytes < before.Bytes);
        Assert.Equal(0, after.UnusedBytes);
        Assert.Equal(before.Metrics, after.Metrics);
    }

    [Theory]
    [InlineData(20, 100, true)]
    [InlineData(19, 20, false)]
    [InlineData(20, 101, false)]
    public void Compacting_is_worthwhile_from_a_fifth_and_twenty_megabytes(long freed, long size, bool expected) =>
        Assert.Equal(expected, DatabaseEndpoints.IsWorthwhile(freed * Megabyte, size * Megabyte));

    [Theory]
    [InlineData(0, 200, 0)]
    [InlineData(0, 199, 1)]
    [InlineData(50, 200, 1)]
    [InlineData(50, 199, 2)]
    public void Hints_appear_only_when_there_is_something_to_do(long unused, long diskFree, int expected) =>
        Assert.Equal(expected, DatabaseEndpoints.Hints(new StorageState(100 * Megabyte, unused * Megabyte, 0, []), diskFree * Megabyte).Count);

    [Fact]
    public void Unknown_disk_space_gives_no_hint() =>
        Assert.Empty(DatabaseEndpoints.Hints(new StorageState(100 * Megabyte, 0, 0, []), null));

    [Fact]
    public async Task Account_database_can_be_inspected_checked_and_compacted()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var added = await browser.PostAsJsonAsync("/api/accounts", new { name = "Anna" }, Token);
        var id = (await added.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;

        var state = await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/{id}/storage", Token);
        var check = await browser.PostAsync($"/api/accounts/{id}/storage/check", null, Token);
        var compact = await browser.PostAsync($"/api/accounts/{id}/storage/compact", null, Token);

        Assert.True(state.GetProperty("bytes").GetInt64() > 0);
        Assert.True(state.GetProperty("diskFreeBytes").GetInt64() > 0);
        Assert.Matches(@"^\d+\.\d+\.\d+$", state.GetProperty("version").GetString());
        var result = await check.Content.ReadFromJsonAsync<JsonElement>(Token);
        Assert.Equal(JsonValueKind.Null, result.GetProperty("problem").ValueKind);
        Assert.False(result.GetProperty("worthwhile").GetBoolean());
        Assert.Equal(HttpStatusCode.NoContent, compact.StatusCode);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(app.DataDirectory, "accounts", id), "*.tmp"));
    }

    private static HealthDatabase Fill(TemporaryDirectory directory)
    {
        var database = new HealthDatabase(Path.Combine(directory.Path, "health.db"), new SourceCatalog("Google", [Steps, Sleep]));
        var archive = new SqliteHealthArchive(database);
        archive.ReplaceDays(Steps, [.. Values(Day), .. Values(Day.AddDays(9))]);
        archive.ReplaceDays(Sleep, [new DataPoint(Day, Day, Day.AddHours(8), 120, "nacht", [], "{}")]);
        return database;
    }

    private static IEnumerable<DataPoint> Values(DateTime start) =>
        Enumerable.Range(0, 2000).Select(i => start.AddSeconds(i)).Select(t => new DataPoint(t, t, t, 120, null, [new MetricValue("steps", 1)], null));
}
