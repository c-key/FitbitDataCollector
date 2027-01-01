using FitbitDataCollector.Core.Domain;
using FitbitDataCollector.Core.Ports;

namespace FitbitDataCollector.Core.Application;

/// <param name="HistoryStart">Bis zu diesem Tag lädt der Abruf alte Daten nach.</param>
/// <param name="LateDataDays">So viele Tage vor dem letzten Tag mit Daten liest der erste Lauf eines Tages erneut.</param>
public sealed record SyncSettings(DateOnly HistoryStart, int LateDataDays);

public enum SyncOutcome
{
    Completed,
    AlreadyRunning,
    NotAuthorized,
    SourceUnreachable,
}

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
    private volatile string? _currentStep;

    /// <summary>Was gerade abgerufen wird, null im Leerlauf.</summary>
    public string? CurrentStep => _currentStep;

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

            var failed = new HashSet<string>();
            await ForEachTypeAsync(types, failed, FetchRecentAsync, cancellationToken);
            await ForEachTypeAsync(types, failed, FetchHistoryAsync, cancellationToken);
            await FetchTracksAsync(cancellationToken);
            return SyncOutcome.Completed;
        }
        catch (ReauthorizationRequiredException)
        {
            return SyncOutcome.NotAuthorized;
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
    private async Task ForEachTypeAsync(
        IReadOnlyList<DataType> types,
        HashSet<string> failed,
        Func<DataType, CancellationToken, Task> fetch,
        CancellationToken cancellationToken)
    {
        foreach (var type in types.Where(t => !failed.Contains(t.Id)))
        {
            try
            {
                await fetch(type, cancellationToken);
                archive.SaveOutcome(type.Id, time.GetUtcNow(), error: null);
            }
            catch (HealthSourceException exception)
            {
                failed.Add(type.Id);
                archive.SaveOutcome(type.Id, time.GetUtcNow(), exception.Message);
            }
        }
    }

    private async Task FetchRecentAsync(DataType type, CancellationToken cancellationToken)
    {
        var today = Today();
        var saved = archive.GetProgress(type.Id);
        var range = saved?.RecentRange(today, archive.GetLastDayWithData(type), settings.LateDataDays)
            ?? SyncProgress.FirstRange(today, settings.HistoryStart);
        var progress = saved ?? SyncProgress.StartingAt(today);
        foreach (var chunk in range.ChunksAscending(type.ChunkDays))
        {
            progress = await FetchChunkAsync(type, chunk, progress, today, cancellationToken);
        }
    }

    private async Task FetchHistoryAsync(DataType type, CancellationToken cancellationToken)
    {
        var today = Today();
        var progress = archive.GetProgress(type.Id) ?? SyncProgress.StartingAt(today);
        foreach (var chunk in progress.HistoryRange(settings.HistoryStart).ChunksDescending(type.ChunkDays))
        {
            progress = await FetchChunkAsync(type, chunk, progress, today, cancellationToken);
        }
    }

    private async Task<SyncProgress> FetchChunkAsync(
        DataType type, DayRange chunk, SyncProgress progress, DateOnly today, CancellationToken cancellationToken)
    {
        _currentStep = $"{type.Id} ab {chunk.Start:yyyy-MM-dd}";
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

        foreach (var exercise in archive.GetExercisesWithoutTrack(TracksPerRun))
        {
            _currentStep = "GPS-Strecken";
            try
            {
                archive.SaveTrack(exercise, await tracks.FetchTrackAsync(exercise, cancellationToken));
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
