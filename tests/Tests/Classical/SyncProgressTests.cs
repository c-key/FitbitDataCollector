using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Tests.Classical;

public class SyncProgressTests
{
    private const int LateDataDays = 7;
    private static readonly DateOnly Today = new(2026, 6, 15);
    private static readonly DateOnly Yesterday = Today.AddDays(-1);

    [Fact]
    public void Later_runs_on_the_same_day_fetch_only_from_the_last_day_with_data()
    {
        var range = new SyncProgress(Today.AddYears(-1), Today).RecentRange(Today, Today, LateDataDays);

        Assert.Equal(new DayRange(Today, Today.AddDays(1)), range);
    }

    [Fact]
    public void First_run_of_a_day_reads_late_data_again()
    {
        var range = new SyncProgress(Today.AddYears(-1), Yesterday).RecentRange(Today, Yesterday, LateDataDays);

        Assert.Equal(new DayRange(Yesterday.AddDays(-LateDataDays), Today.AddDays(1)), range);
    }

    [Fact]
    public void Days_without_watch_contact_are_fetched_once_data_arrives()
    {
        var lastData = Today.AddDays(-5);

        var range = new SyncProgress(Today.AddYears(-1), Today).RecentRange(Today, lastData, LateDataDays);

        Assert.Equal(lastData, range.Start);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-730)]
    public void Type_the_device_does_not_record_costs_only_the_new_days(int? lastDataDaysFromToday)
    {
        DateOnly? lastData = lastDataDaysFromToday is { } days ? Today.AddDays(days) : null;

        var range = new SyncProgress(Today.AddYears(-3), Today).RecentRange(Today, lastData, LateDataDays);

        Assert.Equal(new DayRange(Today, Today.AddDays(1)), range);
    }

    [Theory]
    [InlineData(-365, -SyncProgress.MaxLookbackDays)]
    [InlineData(-10, -10)]
    public void First_range_never_starts_before_the_history(int historyStart, int expectedStart)
    {
        var range = SyncProgress.FirstRange(Today, Today.AddDays(historyStart));

        Assert.Equal(new DayRange(Today.AddDays(expectedStart), Today.AddDays(1)), range);
    }

    [Fact]
    public void Long_pause_of_the_collector_leaves_no_gap()
    {
        var lastRun = Today.AddDays(-200);

        var range = new SyncProgress(Today.AddYears(-3), lastRun).RecentRange(Today, lastRun, LateDataDays);

        Assert.True(range.Start <= lastRun);
    }

    [Fact]
    public void Fetched_history_moves_only_the_start()
    {
        var progress = SyncProgress.StartingAt(Today).Include(new DayRange(Today.AddDays(-30), Today), Today);

        Assert.Equal(new SyncProgress(Today.AddDays(-30), Today), progress);
    }

    [Fact]
    public void Interrupted_run_marks_only_the_fetched_days()
    {
        var progress = new SyncProgress(Today.AddDays(-60), Today.AddDays(-30)).Include(new DayRange(Today.AddDays(-30), Today.AddDays(-20)), Today);

        Assert.Equal(new SyncProgress(Today.AddDays(-60), Today.AddDays(-21)), progress);
    }

    [Fact]
    public void Tomorrow_is_never_marked_as_fetched()
    {
        var progress = new SyncProgress(Today.AddDays(-30), Yesterday).Include(new DayRange(Yesterday, Today.AddDays(5)), Today);

        Assert.Equal(Today, progress.Until);
    }

    [Fact]
    public void Complete_history_needs_no_further_fetch()
    {
        var start = Today.AddYears(-1);

        Assert.True(new SyncProgress(start, Today).HistoryRange(start).IsEmpty);
    }
}
