using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;
using HealthDataCollector.Sqlite;
using Microsoft.AspNetCore.DataProtection;

namespace HealthDataCollector.Web;

/// <summary>Verbindet für ein Konto den Kern mit den Adaptern.</summary>
internal sealed class AccountFactory(
    CollectorOptions options,
    IHttpClientFactory httpClients,
    GoogleOAuthClient oauth,
    IDataProtectionProvider protection,
    TimeProvider time,
    ILoggerFactory loggers)
{
    private int _demoPersons;

    public Account Create(AccountFolder folder)
    {
        var store = new ProtectedTokenStore(folder.TokenPath, protection, loggers.CreateLogger<ProtectedTokenStore>());
        var tokens = new AccessTokenProvider(store, oauth, time);
        var (source, tracks) = CreateSource(tokens);
        var database = new HealthDatabase(folder.DatabasePath, source.DataTypes);
        var settings = new SyncSettings(
            options.HistoryStart ?? DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddYears(-3),
            options.LateDataDays);
        return new Account(
            folder,
            database,
            source,
            tokens,
            new SyncService(source, tracks, new SqliteHealthArchive(database), settings, time),
            TimeSpan.FromMinutes(options.SyncIntervalMinutes),
            time,
            loggers.CreateLogger<Account>());
    }

    private (IHealthSource Source, ITrackSource Tracks) CreateSource(AccessTokenProvider tokens)
    {
        if (options.Demo)
        {
            var demo = new DemoHealthSource(time, _demoPersons++);
            return (demo, demo);
        }

        var google = new GoogleHealthSource(httpClients.CreateClient("google"), tokens, time);
        return (google, google);
    }
}
