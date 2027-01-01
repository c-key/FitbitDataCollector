using System.Threading.Channels;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Web;

internal sealed record LastRun(DateTimeOffset At, SyncOutcome? Outcome);

/// <summary>Ein Konto mit eigener Datenbank, eigener Anmeldung und eigenem Abruf.</summary>
internal sealed partial class Account(
    AccountFolder folder,
    HealthDatabase database,
    IHealthSource source,
    AccessTokenProvider tokens,
    SyncService sync,
    TimeSpan interval,
    TimeProvider time,
    ILogger<Account> logger) : IDisposable
{
    private readonly Channel<bool> _requests =
        Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    public string Id => folder.Id;

    public string Name => folder.Profile.Name;

    public string? GoogleUserId => folder.Profile.GoogleUserId;

    public string? PasswordHash => folder.Profile.PasswordHash;

    public IHealthSource Source => source;

    public IHealthQueries Queries { get; } = new SqliteHealthQueries(database);

    public AccessTokenProvider Tokens => tokens;

    public string? CurrentStep => sync.CurrentStep;

    /// <summary>Outcome ist null, wenn der Lauf mit einem unerwarteten Fehler abbrach.</summary>
    public LastRun? LastRun { get; private set; }

    /// <summary>Bindet Endpunkte an das Konto aus der Adresse. Unbekannte und fremde Kennungen beantwortet ASP.NET mit 400.</summary>
    public static ValueTask<Account?> BindAsync(HttpContext context) => ValueTask.FromResult(
        context.RequestServices.GetRequiredService<AccountAccess>().Find(context.User, context.GetRouteValue("accountId") as string));

    public void Dispose()
    {
        sync.Dispose();
        tokens.Dispose();
        database.Dispose();
    }

    /// <param name="passwordHash">null sperrt den Zugang.</param>
    public void SetPasswordHash(string? passwordHash) => folder.Update(profile => profile with { PasswordHash = passwordHash });

    public void RequestRun() => _requests.Writer.TryWrite(true);

    /// <summary>Merkt sich das Google-Konto und die Anmeldung und ruft sofort Daten ab.</summary>
    public void Connect(string googleUserId, OAuthToken token)
    {
        folder.Update(profile => profile with { GoogleUserId = googleUserId });
        tokens.Accept(token);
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
            var outcome = await sync.RunAsync(stoppingToken);
            LastRun = new LastRun(time.GetUtcNow(), outcome);
            LogOutcome(logger, Id, outcome);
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

    private async Task WaitForNextRunAsync(CancellationToken stoppingToken)
    {
        using var timeout = new CancellationTokenSource(interval, time);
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
    [LoggerMessage(LogLevel.Information, "Konto {Account}: Abruf beendet ({Outcome})")]
    private static partial void LogOutcome(ILogger logger, string account, SyncOutcome outcome);

    [LoggerMessage(LogLevel.Error, "Konto {Account}: Abruf abgebrochen")]
    private static partial void LogFailure(ILogger logger, string account, Exception exception);
}
