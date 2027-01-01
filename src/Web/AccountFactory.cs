using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using HealthDataCollector.Sqlite;
using Microsoft.AspNetCore.DataProtection;

namespace HealthDataCollector.Web;

/// <summary>Verbindet für ein Konto den Kern mit den Adaptern.</summary>
internal sealed class AccountFactory(
    CollectorOptions options,
    IHttpClientFactory httpClients,
    GoogleOAuthClient oauth,
    GarminLoginClient garminLogin,
    IDataProtectionProvider protection,
    TimeProvider time,
    ILoggerFactory loggers)
{
    private int _demoPersons;

    public Account Create(AccountFolder folder)
    {
        var (source, tracks, connection, records) = CreateSource(folder);
        var database = new HealthDatabase(folder.DatabasePath, source.DataTypes);
        var settings = new SyncSettings(
            options.HistoryStart ?? DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddYears(-3),
            options.LateDataDays);
        return new Account(
            folder,
            database,
            source,
            connection,
            records,
            new SyncService(source, tracks, new SqliteHealthArchive(database), settings, time),
            TimeSpan.FromMinutes(options.SyncIntervalMinutes),
            time,
            loggers.CreateLogger<Account>());
    }

    private SourceAdapter CreateSource(AccountFolder folder)
    {
        if (folder.Profile.Source == SourceKind.Garmin)
        {
            var keys = new ProtectedApiKeyStore(folder.ApiKeyPath, protection, loggers.CreateLogger<ProtectedApiKeyStore>());
            var login = new GarminTokenProvider(keys, garminLogin, time);
            var garmin = new GarminHealthSource(httpClients.CreateClient("garmin"), login, time);
            return new SourceAdapter(garmin, garmin, login, new GarminRecordReader());
        }

        var store = new ProtectedTokenStore(folder.TokenPath, protection, loggers.CreateLogger<ProtectedTokenStore>());
        var tokens = new AccessTokenProvider(store, oauth, time);
        if (options.Demo)
        {
            var demo = new DemoHealthSource(time, _demoPersons++);
            return new SourceAdapter(demo, demo, tokens, new GoogleRecordReader());
        }

        var google = new GoogleHealthSource(httpClients.CreateClient("google"), tokens, time);
        return new SourceAdapter(google, google, tokens, new GoogleRecordReader());
    }

    private sealed record SourceAdapter(IHealthSource Source, ITrackSource Tracks, ISourceConnection Connection, IRecordReader Records);
}
