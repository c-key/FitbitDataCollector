using System.Globalization;
using System.Threading.Channels;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Web;

/// <param name="RetryAt">Ende der Pause, wenn die Quelle die Anfragen begrenzt.</param>
internal sealed record LastRun(DateTimeOffset At, SyncOutcome? Outcome, DateTimeOffset? RetryAt = null);

/// <summary>Ein Konto mit eigener Datenbank, eigener Anmeldung und eigenem Abruf.</summary>
internal sealed partial class Account(
    AccountFolder folder,
    HealthDatabase database,
    IHealthArchive archive,
    ISettingsStore settings,
    IHealthSource source,
    ISourceConnection connection,
    IRecordReader records,
    SyncService sync,
    TimeSpan interval,
    TimeProvider time,
    ILogger<Account> logger) : IDisposable
{
    /// <summary>So oft meldet die Konsole den Stand eines laufenden Abrufs.</summary>
    private static readonly TimeSpan ReportInterval = TimeSpan.FromSeconds(10);

    private readonly Channel<bool> _requests =
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public string Id => folder.Id;

    public string Name => folder.Profile.Name;

    public SourceKind Kind => folder.Profile.Source;

    public string? SourceUserId => folder.Profile.SourceUserId;

    public string? PasswordHash => folder.Profile.PasswordHash;

    public IHealthSource Source => source;

    /// <summary>null, wenn die Quelle keine Beschreibung ihrer Felder zum Vergleich hat.</summary>
    public IFieldInspector? Inspector => source as IFieldInspector;

    public IHealthQueries Queries { get; } = new PersonalizedQueries(new SqliteHealthQueries(database), settings);

    public CycleOutlook Cycle { get; } = new(new SqliteHealthQueries(database), settings);

    public WeekReport Week => new(Queries, records);

    public Relations Relations => new(Queries);

    public IHealthArchive Archive => archive;

    public ISettingsStore Settings => settings;

    public IRecordReader Records => records;

    public DatabaseExport Export { get; } = new(new SqliteHealthExport(database, records), folder.DirectoryPath, folder.Profile.Source.ToString());

    public DatabaseMaintenance Maintenance { get; } = new(database);

    /// <summary>null, wenn das Betriebssystem den freien Platz nicht nennt, zum Beispiel bei Netzwerkpfaden unter Windows.</summary>
    public long? FreeDiskBytes
    {
        get
        {
            try
            {
                return new DriveInfo(Path.GetFullPath(folder.DirectoryPath)).AvailableFreeSpace;
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    public ISourceConnection Connection => connection;

    /// <summary>Was gerade abgerufen wird, null im Leerlauf.</summary>
    public SyncStep? CurrentStep => sync.CurrentStep;

    public DateOnly HistoryStart => sync.HistoryStart;

    /// <summary>Outcome ist null, wenn der Lauf mit einem unerwarteten Fehler abbrach.</summary>
    public LastRun? LastRun { get; private set; }

    /// <summary>Bindet Endpunkte an das Konto aus der Adresse. Unbekannte und fremde Kennungen beantwortet ASP.NET mit 400.</summary>
    public static ValueTask<Account?> BindAsync(HttpContext context) => ValueTask.FromResult(
        context.RequestServices.GetRequiredService<AccountAccess>().Find(context.User, context.GetRouteValue("accountId") as string));

    public void Dispose()
    {
        sync.Dispose();
        connection.Dispose();
        database.Dispose();
    }

    /// <param name="passwordHash">null sperrt den Zugang.</param>
    public void SetPasswordHash(string? passwordHash) => folder.Update(profile => profile with { PasswordHash = passwordHash });

    public void RequestRun() => _requests.Writer.TryWrite(true);

    /// <summary>Merkt sich die Person und ihre Anmeldung und ruft sofort Daten ab.</summary>
    public void Connect(string sourceUserId, Action saveLogin)
    {
        folder.Update(profile => profile with { SourceUserId = sourceUserId });
        saveLogin();
        RequestRun();
    }

    /// <summary>Ruft Daten im festen Abstand ab und sofort, wenn jemand es anfordert.</summary>
    public async Task RunLoopAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);
                await WaitForNextRunAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Die Anwendung wird beendet.
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            var outcome = await RunWithReportsAsync(stoppingToken);
            DateTimeOffset? retryAt = outcome == SyncOutcome.RetryLater ? sync.RetryAt : null;
            LastRun = new LastRun(time.GetUtcNow(), outcome, retryAt);
            if (outcome == SyncOutcome.NotAuthorized)
            {
                LogNotConnected(logger, Id, Kind);
            }
            else if (retryAt is { } end)
            {
                LogPause(logger, Id, Kind, TimeZoneInfo.ConvertTime(end, time.LocalTimeZone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
            }
            else
            {
                LogOutcome(logger, Id, outcome, DescribeCoverage());
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
#pragma warning disable CA1031 // Ein unerwarteter Fehler darf weder dieses noch andere Konten dauerhaft anhalten.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LastRun = new LastRun(time.GetUtcNow(), null);
            LogFailure(logger, Id, exception);
        }
    }

    private async Task<SyncOutcome> RunWithReportsAsync(CancellationToken stoppingToken)
    {
        LogStart(logger, Id, HistoryStart.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

        // Eigener Task, weil eine Quelle ohne Wartezeit wie die Demo sonst die Meldungen aufhält.
        var run = Task.Run(() => sync.RunAsync(stoppingToken), stoppingToken);
        using var finished = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        while (await Task.WhenAny(run, Task.Delay(ReportInterval, time, finished.Token)) != run)
        {
            if (sync.CurrentStep is { } step)
            {
                LogProgress(logger, Id, Describe(step));
            }
        }

        await finished.CancelAsync();
        return await run;
    }

    private string Describe(SyncStep step) => step.Phase switch
    {
        SyncPhase.Recent => $"neueste Tage {step.Percent} %, {step.DataTypeId} {Days(step.Range)}",
        SyncPhase.History => $"ältere Tage bis {HistoryStart:yyyy-MM-dd} {step.Percent} %, {step.DataTypeId} {Days(step.Range)}",
        _ => $"GPS-Strecken {step.Percent} %",
    };

    private static string Days(DayRange? range) =>
        range is { } days ? $"{days.Start:yyyy-MM-dd} bis {days.End.AddDays(-1):yyyy-MM-dd}" : "";

    private string DescribeCoverage()
    {
        var outcomes = Queries.GetOutcomes();
        var errors = outcomes.Count(o => o.LastError is not null);
        var fetched = Queries.GetSources().Where(s => !s.IsImported).ToList();
        var days = fetched.Count == 0
            ? "noch keine Daten"
            : $"Daten von {fetched.Min(s => s.FirstDay):yyyy-MM-dd} bis {fetched.Max(s => s.LastDay):yyyy-MM-dd}";
        return errors == 0 ? days : $"{days}, {errors} Datentypen mit Fehler";
    }

    /// <summary>Nach einer Pause geht es sofort weiter. Der Abgleich nach spätestens einem Tag fragt die Quelle nicht an.</summary>
    private TimeSpan TimeUntilNextRun() => LastRun?.RetryAt is { } retryAt
        ? TimeSpan.FromTicks(Math.Clamp((retryAt - time.GetUtcNow()).Ticks, 0, TimeSpan.TicksPerDay))
        : interval;

    private async Task WaitForNextRunAsync(CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(TimeUntilNextRun(), time);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, timeout.Token);
        try
        {
            await _requests.Reader.ReadAsync(linked.Token);
        }
        catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested)
        {
            // Wartezeit abgelaufen, der nächste planmäßige Lauf ist dran.
        }
    }

    // Protokolle nennen nur die zufällige Kennung, nicht den Namen.
    [LoggerMessage(LogLevel.Information, "Konto {Account}: Abruf beendet ({Outcome}), {Coverage}")]
    private static partial void LogOutcome(ILogger logger, string account, SyncOutcome outcome, string coverage);

    [LoggerMessage(LogLevel.Information, "Konto {Account}: Abruf beginnt, Ziel sind Daten ab {HistoryStart}")]
    private static partial void LogStart(ILogger logger, string account, string historyStart);

    [LoggerMessage(LogLevel.Information, "Konto {Account}: Abruf läuft, {Progress}")]
    private static partial void LogProgress(ILogger logger, string account, string progress);

    [LoggerMessage(LogLevel.Information, "Konto {Account}: nicht mit {Source} verbunden. Das geht nur im Browser, in der Oberfläche des Collectors")]
    private static partial void LogNotConnected(ILogger logger, string account, SourceKind source);

    [LoggerMessage(LogLevel.Warning, "Konto {Account}: {Source} begrenzt die Anfragen. Pause bis {RetryAt}, danach geht der Abruf von selbst weiter")]
    private static partial void LogPause(ILogger logger, string account, SourceKind source, string retryAt);

    [LoggerMessage(LogLevel.Error, "Konto {Account}: Abruf abgebrochen")]
    private static partial void LogFailure(ILogger logger, string account, Exception exception);
}
