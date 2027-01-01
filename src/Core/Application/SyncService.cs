using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="HistoryStart">Bis zu diesem Tag lädt der Abruf alte Daten nach.</param>
/// <param name="LateDataDays">So viele Tage vor dem letzten Tag mit Daten liest der erste Lauf eines Tages erneut.</param>
public sealed record SyncSettings(DateOnly HistoryStart, int LateDataDays);

public enum SyncOutcome
{
    Completed,
    AlreadyRunning,
    NotAuthorized,
    SourceUnreachable,

    /// <summary>Die Quelle hat ein Limit gemeldet, bis <see cref="SyncService.RetryAt"/> fragt kein Lauf an.</summary>
    RetryLater,
}

public enum SyncPhase
{
    /// <summary>Die neuesten Tage aller Datentypen.</summary>
    Recent,

    /// <summary>Ältere Tage, rückwärts.</summary>
    History,

    /// <summary>GPS-Strecken der Trainings.</summary>
    Tracks,
}

/// <param name="Range">Zeitraum der laufenden Anfrage, null bei GPS-Strecken.</param>
/// <param name="Percent">Erledigter Anteil der Phase, gemessen an der Zahl der Abschnitte.</param>
public sealed record SyncStep(SyncPhase Phase, string DataTypeId, DayRange? Range, int Percent);

/// <summary>Anwendungsfall „Daten abrufen“: erst das Neue für alle Datentypen, dann die Historie rückwärts.</summary>
public sealed class SyncService(
    IHealthSource source,
    ITrackSource tracks,
    IHealthArchive archive,
    SyncSettings settings,
    TimeProvider time) : IDisposable
{
    private const int TracksPerRun = 50;
    private const string ExerciseTypeId = "exercise";

    private readonly SemaphoreSlim _running = new(1, 1);
    private volatile SyncStep? _currentStep;

    /// <summary>Was gerade abgerufen wird, null im Leerlauf.</summary>
    public SyncStep? CurrentStep => _currentStep;

    /// <summary>Ende der Pause, die die Quelle zuletzt verlangt hat.</summary>
    public DateTimeOffset RetryAt { get; private set; }

    public DateOnly HistoryStart => settings.HistoryStart;

    public void Dispose() => _running.Dispose();

    public async Task<SyncOutcome> RunAsync(CancellationToken cancellationToken)
    {
        if (!await _running.WaitAsync(0, cancellationToken))
        {
            return SyncOutcome.AlreadyRunning;
        }

        try
        {
            var types = await source.GetGrantedTypesAsync(cancellationToken);
            if (types.Count == 0)
            {
                return SyncOutcome.NotAuthorized;
            }

            if (time.GetUtcNow() < RetryAt)
            {
                return SyncOutcome.RetryLater;
            }

            var failed = new HashSet<string>();
            await FetchPhaseAsync(SyncPhase.Recent, types, failed, PlanRecent, cancellationToken);
            await FetchPhaseAsync(SyncPhase.History, types, failed, PlanHistory, cancellationToken);
            await FetchTracksAsync(cancellationToken);
            return SyncOutcome.Completed;
        }
        catch (ReauthorizationRequiredException)
        {
            return SyncOutcome.NotAuthorized;
        }
        catch (RetryLaterException exception)
        {
            RetryAt = exception.RetryAt;
            return SyncOutcome.RetryLater;
        }
        catch (HttpRequestException)
        {
            // Ohne Netz würde jeder weitere Datentyp genauso scheitern.
            return SyncOutcome.SourceUnreachable;
        }
        finally
        {
            _currentStep = null;
            _running.Release();
        }
    }

    /// <summary>Ein Datentyp, den die Quelle ablehnt, hält die übrigen nicht auf.</summary>
    private async Task FetchPhaseAsync(
        SyncPhase phase,
        IReadOnlyList<DataType> types,
        HashSet<string> failed,
        Func<DataType, DateOnly, FetchPlan> plan,
        CancellationToken cancellationToken)
    {
        // Der Plan steht vor dem ersten Abruf fest, sonst wäre der Anteil nicht bekannt.
        var today = Today();
        var plans = types.Where(t => !failed.Contains(t.Id)).Select(t => plan(t, today)).ToList();
        var total = plans.Sum(p => p.Chunks.Count);
        var before = 0;
        foreach (var (type, saved, chunks) in plans)
        {
            try
            {
                var progress = saved;
                for (var i = 0; i < chunks.Count; i++)
                {
                    _currentStep = new SyncStep(phase, type.Id, chunks[i], (before + i) * 100 / total);
                    progress = await FetchChunkAsync(type, chunks[i], progress, today, cancellationToken);
                }

                archive.SaveOutcome(type.Id, time.GetUtcNow(), error: null);
            }
            catch (HealthSourceException exception)
            {
                failed.Add(type.Id);
                archive.SaveOutcome(type.Id, time.GetUtcNow(), exception.Message);
            }

            before += chunks.Count;
        }
    }

    private FetchPlan PlanRecent(DataType type, DateOnly today)
    {
        var saved = archive.GetProgress(type.Id);
        var range = saved?.RecentRange(today, archive.GetLastDayWithData(type), settings.LateDataDays)
            ?? SyncProgress.FirstRange(today, settings.HistoryStart);
        return new FetchPlan(type, saved ?? SyncProgress.StartingAt(today), [.. range.ChunksAscending(type.ChunkDays)]);
    }

    private FetchPlan PlanHistory(DataType type, DateOnly today)
    {
        var progress = archive.GetProgress(type.Id) ?? SyncProgress.StartingAt(today);
        return new FetchPlan(type, progress, [.. progress.HistoryRange(settings.HistoryStart).ChunksDescending(type.ChunkDays)]);
    }

    private async Task<SyncProgress> FetchChunkAsync(
        DataType type, DayRange chunk, SyncProgress progress, DateOnly today, CancellationToken cancellationToken)
    {
        var points = await source.FetchAsync(type, chunk, cancellationToken);
        archive.ReplaceDays(type, points);

        // Nach jedem Stück speichern: Ein abgebrochener Lauf macht dort weiter.
        var updated = progress.Include(chunk, today);
        archive.SaveProgress(type.Id, updated);
        return updated;
    }

    private async Task FetchTracksAsync(CancellationToken cancellationToken)
    {
        if (!await tracks.IsGrantedAsync(cancellationToken))
        {
            return;
        }

        var exercises = archive.GetExercisesWithoutTrack(TracksPerRun);
        for (var i = 0; i < exercises.Count; i++)
        {
            _currentStep = new SyncStep(SyncPhase.Tracks, ExerciseTypeId, null, i * 100 / exercises.Count);
            try
            {
                archive.SaveTrack(exercises[i], await tracks.FetchTrackAsync(exercises[i], cancellationToken));
            }
            catch (HealthSourceException exception)
            {
                archive.SaveOutcome(ExerciseTypeId, time.GetUtcNow(), $"GPS-Strecke: {exception.Message}");
                return;
            }
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    private sealed record FetchPlan(DataType Type, SyncProgress Progress, IReadOnlyList<DayRange> Chunks);
}
