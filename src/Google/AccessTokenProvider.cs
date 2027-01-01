using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Google;

/// <summary>Liefert ein gültiges Access-Token und erneuert es bei Bedarf.</summary>
public sealed class AccessTokenProvider(ITokenStore store, GoogleOAuthClient oauth, TimeProvider time) : IDisposable
{
    private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(2);

    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>Gesetzt, nachdem Google die Erneuerung abgelehnt hat. Der Nutzer muss sich neu anmelden.</summary>
    public bool IsExpired { get; private set; }

    public IReadOnlyList<string> GrantedScopes => store.Load()?.Scopes ?? [];

    public void Dispose() => _lock.Dispose();

    public void Accept(OAuthToken token)
    {
        store.Save(token);
        IsExpired = false;
    }

    /// <param name="rejectedToken">Token, das die API gerade mit 401 abgelehnt hat.</param>
    public async Task<string> GetAsync(string? rejectedToken, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var token = store.Load() ?? throw new ReauthorizationRequiredException("Keine Anmeldung vorhanden.");
            if (token.AccessToken != rejectedToken && token.ExpiresAt - time.GetUtcNow() > RenewBefore)
            {
                return token.AccessToken;
            }

            var renewed = await oauth.RefreshAsync(token, cancellationToken);
            Accept(renewed);
            return renewed.AccessToken;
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

    /// <summary>Widerruft den Zugriff bei Google und löscht das Token in jedem Fall lokal.</summary>
    public async Task<bool> DisconnectAsync(CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            var revoked = store.Load() is not { } token || await oauth.RevokeAsync(token, cancellationToken);
            store.Delete();
            IsExpired = false;
            return revoked;
        }
        finally
        {
            _lock.Release();
        }
    }
}
