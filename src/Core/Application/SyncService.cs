using System.Collections.Concurrent;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <param name="HistoryStart">Bis zu diesem Tag lädt der Abruf alte Daten nach.</param>
/// <param name="LateDataDays">So viele Tage vor dem letzten Tag mit Daten liest der erste Lauf eines Tages erneut.</param>
/// <param name="RecentInterval">So oft holt ein langer Lauf zwischendurch die neuesten Tage.</param>
public sealed record SyncSettings(DateOnly HistoryStart, int LateDataDays, TimeSpan RecentInterval);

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

    /// <summary>Ein Zeitraum, den jemand erneut angefordert hat.</summary>
    Reload,

    /// <summary>Ältere Tage, rückwärts.</summary>
    History,

    /// <summary>GPS-Strecken der Trainings.</summary>
    Tracks,
}

/// <param name="Range">Zeitraum der laufenden Anfrage, null bei GPS-Strecken.</param>
/// <param name="Percent">Erledigter Anteil der Phase, gemessen an der Zahl der Abschnitte.</param>
public sealed record SyncStep(SyncPhase Phase, string DataTypeId, DayRange? Range, int Percent);

/// <summary>
/// Anwendungsfall „Daten abrufen“: erst das Neue für alle Datentypen, dann angeforderte Zeiträume, dann die Historie rückwärts.
/// Die Historie kann Stunden dauern, deshalb holt der Lauf das Neue zwischendurch erneut.
/// </summary>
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
    /// <summary>Was vom angeforderten Zeitraum je Datentyp noch fehlt. Bleibt nach einer Unterbrechung für den nächsten Lauf stehen.</summary>
    private readonly ConcurrentDictionary<string, DayRange> _reload = new();
    private volatile SyncStep? _currentStep;
    private DateTimeOffset _recentFetchedAt;

    /// <summary>Was gerade abgerufen wird, null im Leerlauf.</summary>
    public SyncStep? CurrentStep => _currentStep;

    /// <summary>Ende der Pause, die die Quelle zuletzt verlangt hat.</summary>
    public DateTimeOffset RetryAt { get; private set; }

    public DateOnly HistoryStart => settings.HistoryStart;

    public void Dispose() => _running.Dispose();

    /// <summary>Merkt einen Zeitraum vor. Der laufende oder nächste Lauf fragt ihn erneut ab, auch wenn er schon abgerufen ist.</summary>
    /// <returns>false, solange ein anderer Zeitraum offen ist.</returns>
    public bool TryRequestReload(DayRange range, IReadOnlyCollection<string> dataTypeIds)
    {
        ArgumentNullException.ThrowIfNull(dataTypeIds);
        lock (_reload)
        {
            if (!_reload.IsEmpty)
            {
                return false;
            }

            foreach (var id in dataTypeIds)
            {
                _reload[id] = range;
            }

            return true;
        }
    }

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
            await FetchRecentAsync(types, failed, cancellationToken);
            await ReloadAsync(types, failed, cancellationToken);
            await FetchHistoryAsync(types, failed, cancellationToken);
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

    private async Task FetchRecentAsync(IReadOnlyList<DataType> types, HashSet<string> failed, CancellationToken cancellationToken)
    {
        var today = Today();
        await FetchPhaseAsync(SyncPhase.Recent, types, failed, t => PlanRecent(t, today), (t, c) => Include(t, c, today), null, cancellationToken);
        _recentFetchedAt = time.GetUtcNow();
    }

    /// <summary>Der Fortschritt bleibt unverändert: Ein Zeitraum vor dem bisher abgerufenen ließe sonst eine Lücke als erledigt erscheinen.</summary>
    private async Task ReloadAsync(IReadOnlyList<DataType> types, HashSet<string> failed, CancellationToken cancellationToken)
    {
        lock (_reload)
        {
            if (_reload.IsEmpty)
            {
                return;
            }
        }

        await FetchPhaseAsync(
            SyncPhase.Reload,
            [.. types.Where(t => !failed.Contains(t.Id))],
            failed,
            t => _reload.TryGetValue(t.Id, out var open) ? [.. open.ChunksAscending(t.ChunkDays)] : [],
            (t, c) => _reload[t.Id] = _reload[t.Id] with { Start = c.End },
            () => RefreshRecentAsync(types, failed, cancellationToken),
            cancellationToken);
        _reload.Clear();
    }

    private Task FetchHistoryAsync(IReadOnlyList<DataType> types, HashSet<string> failed, CancellationToken cancellationToken)
    {
        var today = Today();
        return FetchPhaseAsync(
            SyncPhase.History,
            [.. types.Where(t => !failed.Contains(t.Id))],
            failed,
            t => PlanHistory(t, today),
            (t, c) => Include(t, c, today),
            async () =>
            {
                await RefreshRecentAsync(types, failed, cancellationToken);
                await ReloadAsync(types, failed, cancellationToken);
            },
            cancellationToken);
    }

    private async Task RefreshRecentAsync(IReadOnlyList<DataType> types, HashSet<string> failed, CancellationToken cancellationToken)
    {
        if (time.GetUtcNow() - _recentFetchedAt >= settings.RecentInterval)
        {
            await FetchRecentAsync(types, failed, cancellationToken);
        }
    }

    /// <summary>Ein Datentyp, den die Quelle ablehnt, hält die übrigen nicht auf.</summary>
    /// <param name="done">Hält nach jedem Abschnitt den Stand fest: Ein abgebrochener Lauf macht dort weiter.</param>
    /// <param name="beforeChunk">Was vor jedem Abschnitt Vorrang hat.</param>
    private async Task FetchPhaseAsync(
        SyncPhase phase,
        IReadOnlyList<DataType> types,
        HashSet<string> failed,
        Func<DataType, IReadOnlyList<DayRange>> plan,
        Action<DataType, DayRange> done,
        Func<Task>? beforeChunk,
        CancellationToken cancellationToken)
    {
        // Der Plan steht vor dem ersten Abruf fest, sonst wäre der Anteil nicht bekannt.
        var plans = types.Select(t => (Type: t, Chunks: plan(t))).ToList();
        var total = plans.Sum(p => p.Chunks.Count);
        var before = 0;
        foreach (var (type, chunks) in plans)
        {
            try
            {
                for (var i = 0; i < chunks.Count; i++)
                {
                    if (beforeChunk is not null)
                    {
                        await beforeChunk();
                    }

                    _currentStep = new SyncStep(phase, type.Id, chunks[i], (before + i) * 100 / total);
                    archive.ReplaceDays(type, await source.FetchAsync(type, chunks[i], cancellationToken));
                    done(type, chunks[i]);
                }

                // Ein Fehler aus einer anderen Phase dieses Laufs soll sichtbar bleiben.
                if (!failed.Contains(type.Id))
                {
                    archive.SaveOutcome(type.Id, time.GetUtcNow(), error: null);
                }
            }
            catch (HealthSourceException exception)
            {
                failed.Add(type.Id);
                archive.SaveOutcome(type.Id, time.GetUtcNow(), exception.Message);
            }

            before += chunks.Count;
        }
    }

    private IReadOnlyList<DayRange> PlanRecent(DataType type, DateOnly today)
    {
        var range = archive.GetProgress(type.Id)?.RecentRange(today, archive.GetLastDayWithData(type), settings.LateDataDays)
            ?? SyncProgress.FirstRange(today, settings.HistoryStart);
        return [.. range.ChunksAscending(type.ChunkDays)];
    }

    private IReadOnlyList<DayRange> PlanHistory(DataType type, DateOnly today) =>
        [.. (archive.GetProgress(type.Id) ?? SyncProgress.StartingAt(today)).HistoryRange(settings.HistoryStart).ChunksDescending(type.ChunkDays)];

    /// <summary>Liest den Stand jedes Mal neu, weil ihn das Neue mitten in der Historie verschiebt.</summary>
    private void Include(DataType type, DayRange chunk, DateOnly today)
    {
        // Ohne Stand beginnt er beim ersten Abschnitt. Mit „heute“ gälten die Tage dazwischen nach einem Abbruch als abgerufen.
        var progress = archive.GetProgress(type.Id) ?? SyncProgress.StartingAt(chunk.Start);
        archive.SaveProgress(type.Id, progress.Include(chunk, today));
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
            catch (UnreadableTrackException exception)
            {
                archive.SaveOutcome(ExerciseTypeId, time.GetUtcNow(), $"GPS-Strecke: {exception.Message}");
            }
            catch (HealthSourceException exception)
            {
                archive.SaveOutcome(ExerciseTypeId, time.GetUtcNow(), $"GPS-Strecke: {exception.Message}");
                return;
            }
        }
    }

    private DateOnly Today() => DateOnly.FromDateTime(time.GetLocalNow().DateTime);
}
