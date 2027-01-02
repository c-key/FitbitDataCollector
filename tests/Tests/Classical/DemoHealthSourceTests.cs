using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Google;
using HealthDataCollector.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Abruf, Parser und Speicher ohne Test-Doubles, nur die Uhr steht still.</summary>
public class DemoHealthSourceTests
{
    [Fact]
    public async Task Complete_run_fills_the_archive_and_a_second_run_changes_nothing()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
        using var directory = new TemporaryDirectory();
        var source = new DemoHealthSource(time, person: 0);
        using var database = new HealthDatabase(Path.Combine(directory.Path, "demo.db"), new SourceCatalog("Google", source.DataTypes));
        var queries = new SqliteHealthQueries(database);
        using var sync = new SyncService(
            source, source, new SqliteHealthArchive(database), new SyncSettings(new DateOnly(2026, 2, 15), 7, TimeSpan.FromHours(1)), time);

        Assert.Equal(SyncOutcome.Completed, await sync.RunAsync(TestContext.Current.CancellationToken));
        var first = queries.GetMetrics();
        Assert.Equal(SyncOutcome.Completed, await sync.RunAsync(TestContext.Current.CancellationToken));

        Assert.Contains(first, m => m.Metric.Key == "sleep_asleep");
        Assert.Equal(first, queries.GetMetrics());
        Assert.Equal(new DateOnly(2026, 2, 15), first.Single(m => m.Metric.Key == "steps").FirstDay);
        Assert.NotEmpty(queries.GetRecords("sleep", new DayRange(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 15)), 100));
        var run = queries.GetRecords("exercise", new DayRange(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 15)), 1).Single();
        var ecg = queries.GetRecords("electrocardiogram", new DayRange(new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 15)), 1).Single();
        Assert.Equal(30, new GoogleRecordReader().ReadElectrocardiogram(queries.GetRecord("electrocardiogram", ecg.Name!)!)!.Seconds);
        Assert.Null(queries.GetRecord("sleep", ecg.Name!));
        Assert.Equal(541, TcxDocument.Read(queries.GetTrack(run.Name!)!).Count);
    }
}
