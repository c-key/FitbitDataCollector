using System.Security.Cryptography;
using System.Text.Json;
using HealthDataCollector.Google;
using Microsoft.AspNetCore.DataProtection;

namespace HealthDataCollector.Web;

/// <summary>Legt das Google-Token verschlüsselt als Datei ab.</summary>
internal sealed partial class ProtectedTokenStore(string path, IDataProtectionProvider protection, ILogger<ProtectedTokenStore> logger)
    : ITokenStore
{
    private readonly IDataProtector _protector = protection.CreateProtector("google-token-v1");
    private readonly Lock _lock = new();
    private OAuthToken? _cached;

    public OAuthToken? Load()
    {
        lock (_lock)
        {
            if (_cached is not null || !File.Exists(path))
            {
                return _cached;
            }

            try
            {
                return _cached = JsonSerializer.Deserialize<OAuthToken>(_protector.Unprotect(File.ReadAllBytes(path)));
            }
            catch (CryptographicException exception)
            {
                // Passiert nach einem Umzug ohne Schlüsselordner. Dann hilft nur eine neue Anmeldung.
                LogUnreadable(logger, exception);
                return null;
            }
        }
    }

    public void Save(OAuthToken token)
    {
        lock (_lock)
        {
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(token)));
            File.Move(temporary, path, overwrite: true);
            _cached = token;
        }
    }

    public void Delete()
    {
        lock (_lock)
        {
            File.Delete(path);
            _cached = null;
        }
    }

    [LoggerMessage(LogLevel.Warning, "Das gespeicherte Google-Token lässt sich nicht entschlüsseln.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);
}
