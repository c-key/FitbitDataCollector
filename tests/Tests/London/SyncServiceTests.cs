using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace HealthDataCollector.Tests.London;

/// <summary>Prüft, in welcher Reihenfolge und mit welchen Aufträgen der Anwendungsfall seine Ports benutzt.</summary>
public sealed class SyncServiceTests : IDisposable
{
    private static readonly DateOnly Today = new(2026, 6, 15);
    private static readonly DateOnly HistoryStart = Today.AddDays(-100);
    private static readonly DataType Steps = new("steps", "Aktivität", 60, []);
    private static readonly DataType Sleep = new("sleep", "Schlaf", 60, []);

    private readonly IHealthSource _source = Substitute.For<IHealthSource>();
    private readonly ITrackSource _tracks = Substitute.For<ITrackSource>();
    private readonly IHealthArchive _archive = Substitute.For<IHealthArchive>();
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly SyncService _sync;

    public SyncServiceTests()
    {
        _sync = new SyncService(_source, _tracks, _archive, new SyncSettings(HistoryStart, LateDataDays: 7), _time);
        Grant(Steps);
        _source.FetchAsync(Arg.Any<DataType>(), Arg.Any<DayRange>(), Arg.Any<CancellationToken>()).Returns([]);
        _archive.GetProgress(Arg.Any<string>()).Returns(new SyncProgress(HistoryStart, Today));
        _archive.GetLastDayWithData(Arg.Any<DataType>()).Returns(Today);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sync.Dispose();

    [Fact]
    public async Task Complete_archive_asks_only_for_today()
    {
        await _sync.RunAsync(Token);

        await _source.Received(1).FetchAsync(Steps, new DayRange(Today, Today.AddDays(1)), Token);
        await _source.Received(1).FetchAsync(Arg.Any<DataType>(), Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Data_is_stored_before_the_progress()
    {
        IReadOnlyList<DataPoint> points = [new(Today.ToDateTime(default), default, default, 0, null, [], null)];
        Fetch(Steps).Returns(points);

        await _sync.RunAsync(Token);

        Received.InOrder(() =>
        {
            _archive.ReplaceDays(Steps, points);
            _archive.SaveProgress("steps", new SyncProgress(HistoryStart, Today));
            // Ein Ergebnis nach den neuen Daten, eins nach der Historie.
            _archive.SaveOutcome("steps", _time.GetUtcNow(), null);
            _archive.SaveOutcome("steps", _time.GetUtcNow(), null);
        });
    }

    [Fact]
    public async Task Recent_days_of_all_types_come_before_any_history()
    {
        Grant(Steps, Sleep);
        _archive.GetProgress(Arg.Any<string>()).Returns(new SyncProgress(Today.AddDays(-60), Today));

        await _sync.RunAsync(Token);

        var recent = new DayRange(Today, Today.AddDays(1));
        var history = new DayRange(HistoryStart, Today.AddDays(-60));
        Received.InOrder(() =>
        {
            _source.FetchAsync(Steps, recent, Token);
            _source.FetchAsync(Sleep, recent, Token);
            _source.FetchAsync(Steps, history, Token);
            _source.FetchAsync(Sleep, history, Token);
        });
    }

    [Fact]
    public async Task Rejected_type_is_reported_and_does_not_stop_the_others()
    {
        Grant(Steps, Sleep);
        Fetch(Steps).ThrowsAsync(new HealthSourceException("HTTP 403"));

        var outcome = await _sync.RunAsync(Token);

        Assert.Equal(SyncOutcome.Completed, outcome);
        _archive.Received(1).SaveOutcome("steps", _time.GetUtcNow(), "HTTP 403");
        _archive.DidNotReceive().SaveProgress("steps", Arg.Any<SyncProgress>());
        _archive.Received().SaveOutcome("sleep", _time.GetUtcNow(), null);
    }

    [Fact]
    public async Task Rejected_type_is_not_asked_for_its_history()
    {
        _archive.GetProgress("steps").Returns(new SyncProgress(Today.AddDays(-60), Today));
        Fetch(Steps).ThrowsAsync(new HealthSourceException("HTTP 403"));

        await _sync.RunAsync(Token);

        await _source.Received(1).FetchAsync(Steps, Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Without_network_the_run_stops_at_once()
    {
        Grant(Steps, Sleep);
        Fetch(Steps).ThrowsAsync(new HttpRequestException("kein Netz"));

        Assert.Equal(SyncOutcome.SourceUnreachable, await _sync.RunAsync(Token));
        await _source.DidNotReceive().FetchAsync(Sleep, Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Limit_ends_the_run_and_blocks_further_runs_until_the_pause_is_over()
    {
        Grant(Steps, Sleep);
        var retryAt = _time.GetUtcNow().AddHours(3);
        Fetch(Steps).ThrowsAsync(new RetryLaterException("HTTP 429", retryAt));

        Assert.Equal(SyncOutcome.RetryLater, await _sync.RunAsync(Token));
        Assert.Equal(retryAt, _sync.RetryAt);
        _time.Advance(TimeSpan.FromHours(3) - TimeSpan.FromSeconds(1));
        Assert.Equal(SyncOutcome.RetryLater, await _sync.RunAsync(Token));

        await _source.Received(1).FetchAsync(Arg.Any<DataType>(), Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
        _archive.DidNotReceiveWithAnyArgs().SaveOutcome(default!, default, default);

        _source.FetchAsync(Steps, Arg.Any<DayRange>(), Arg.Any<CancellationToken>()).Returns([]);
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(SyncOutcome.Completed, await _sync.RunAsync(Token));
    }

    [Fact]
    public async Task Without_login_nothing_is_fetched()
    {
        Grant();

        Assert.Equal(SyncOutcome.NotAuthorized, await _sync.RunAsync(Token));
        await _source.DidNotReceive().FetchAsync(Arg.Any<DataType>(), Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Expired_login_is_reported()
    {
        Fetch(Steps).ThrowsAsync(new ReauthorizationRequiredException("abgelaufen"));

        Assert.Equal(SyncOutcome.NotAuthorized, await _sync.RunAsync(Token));
    }

    [Fact]
    public async Task Second_run_at_the_same_time_is_refused()
    {
        var pending = new TaskCompletionSource<IReadOnlyList<DataPoint>>();
        Fetch(Steps).Returns(pending.Task);
        var first = _sync.RunAsync(Token);

        Assert.Equal(SyncOutcome.AlreadyRunning, await _sync.RunAsync(Token));
        Assert.NotNull(_sync.CurrentStep);

        pending.SetResult([]);
        Assert.Equal(SyncOutcome.Completed, await first);
        Assert.Null(_sync.CurrentStep);
    }

    [Fact]
    public async Task Tracks_are_fetched_only_with_location_permission()
    {
        _archive.GetExercisesWithoutTrack(Arg.Any<int>()).Returns(["lauf-1"]);
        _tracks.FetchTrackAsync("lauf-1", Arg.Any<CancellationToken>()).Returns("<tcx/>");

        await _sync.RunAsync(Token);
        _archive.DidNotReceive().SaveTrack(Arg.Any<string>(), Arg.Any<string?>());

        _tracks.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(true);
        await _sync.RunAsync(Token);
        _archive.Received(1).SaveTrack("lauf-1", "<tcx/>");
    }

    [Fact]
    public async Task Rejected_track_is_reported_and_ends_the_track_step()
    {
        _tracks.IsGrantedAsync(Arg.Any<CancellationToken>()).Returns(true);
        _archive.GetExercisesWithoutTrack(Arg.Any<int>()).Returns(["lauf-1", "lauf-2"]);
        _tracks.FetchTrackAsync("lauf-1", Arg.Any<CancellationToken>()).ThrowsAsync(new HealthSourceException("HTTP 403"));

        Assert.Equal(SyncOutcome.Completed, await _sync.RunAsync(Token));

        _archive.Received(1).SaveOutcome("exercise", _time.GetUtcNow(), "GPS-Strecke: HTTP 403");
        await _tracks.DidNotReceive().FetchTrackAsync("lauf-2", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Step_names_phase_type_days_and_share_of_the_phase()
    {
        Grant(Steps, Sleep);
        _archive.GetProgress(Arg.Any<string>()).Returns(new SyncProgress(Today, Today));
        var steps = new List<SyncStep?>();
        _source.FetchAsync(Arg.Any<DataType>(), Arg.Any<DayRange>(), Arg.Any<CancellationToken>())
            .Returns(_ => { steps.Add(_sync.CurrentStep); return []; });

        await _sync.RunAsync(Token);

        // Zwei Typen mit je zwei Abschnitten Historie.
        Assert.Equal(
            [
                new SyncStep(SyncPhase.Recent, "steps", new DayRange(Today, Today.AddDays(1)), 0),
                new SyncStep(SyncPhase.Recent, "sleep", new DayRange(Today, Today.AddDays(1)), 50),
                new SyncStep(SyncPhase.History, "steps", new DayRange(Today.AddDays(-60), Today), 0),
                new SyncStep(SyncPhase.History, "steps", new DayRange(HistoryStart, Today.AddDays(-60)), 25),
                new SyncStep(SyncPhase.History, "sleep", new DayRange(Today.AddDays(-60), Today), 50),
                new SyncStep(SyncPhase.History, "sleep", new DayRange(HistoryStart, Today.AddDays(-60)), 75),
            ],
            steps);
    }

    [Fact]
    public async Task Skipped_days_of_a_rejected_type_count_as_done()
    {
        Grant(Steps, Sleep);
        _archive.GetProgress(Arg.Any<string>()).Returns(new SyncProgress(Today, Today));
        Fetch(Steps).Returns(_ => _sync.CurrentStep!.Phase == SyncPhase.History ? throw new HealthSourceException("HTTP 500") : []);
        var percents = new List<int>();
        Fetch(Sleep).Returns(_ => { percents.Add(_sync.CurrentStep!.Percent); return []; });

        await _sync.RunAsync(Token);

        Assert.Equal([50, 50, 75], percents);
    }

    private void Grant(params DataType[] types) => _source.GetGrantedTypesAsync(Arg.Any<CancellationToken>()).Returns(types);

    private Task<IReadOnlyList<DataPoint>> Fetch(DataType type) =>
        _source.FetchAsync(type, Arg.Any<DayRange>(), Arg.Any<CancellationToken>());
}
