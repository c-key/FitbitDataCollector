using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;

namespace HealthDataCollector.Garmin;

/// <summary>Verschlüsselte Ablage des API-Schlüssels, umgesetzt im Host.</summary>
public interface IApiKeyStore
{
    string? Load();

    void Save(string value);

    void Delete();
}

/// <summary>Liefert ein gültiges Access-Token. Ein Refresh-Token gibt es nicht, der Schlüssel wird neu getauscht.</summary>
public sealed class GarminTokenProvider(IApiKeyStore store, GarminLoginClient login, TimeProvider time)
    : IAccessTokens, ISourceConnection
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _lock = new(1, 1);
    private GarminToken? _token;

    public bool IsExpired { get; private set; }

    public bool HasKey => store.Load() is not null;

    public void Dispose() => _lock.Dispose();

    public void Accept(string apiKey, GarminToken token)
    {
        store.Save(apiKey);
        _token = token;
        IsExpired = false;
    }

    public async Task<string> GetAsync(string? rejectedToken, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var key = store.Load() ?? throw new ReauthorizationRequiredException("Kein API-Schlüssel hinterlegt.");
            if (_token is null || _token.AccessToken == rejectedToken || _token.ExpiresAt - time.GetUtcNow() <= RenewBefore)
            {
                _token = await login.ExchangeAsync(key, cancellationToken);
                IsExpired = false;
            }

            return _token.AccessToken;
        }
        catch (ReauthorizationRequiredException)
        {
            IsExpired = true;
            throw;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Löscht den Schlüssel hier. Bei Garmin kann ihn nur der Nutzer selbst löschen.</summary>
    public async Task<bool> DisconnectAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var hadKey = HasKey;
            store.Delete();
            _token = null;
            IsExpired = false;
            return !hadKey;
        }
        finally
        {
            _lock.Release();
        }
    }
}
