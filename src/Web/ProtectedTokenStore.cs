using System.Security.Cryptography;
using System.Text.Json;
using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using Microsoft.AspNetCore.DataProtection;

namespace HealthDataCollector.Web;

internal sealed class ProtectedTokenStore(string path, IDataProtectionProvider protection, ILogger<ProtectedTokenStore> logger)
    : ProtectedFile<OAuthToken>(path, "google-token-v1", protection, logger), ITokenStore;

internal sealed class ProtectedApiKeyStore(string path, IDataProtectionProvider protection, ILogger<ProtectedApiKeyStore> logger)
    : ProtectedFile<string>(path, "garmin-key-v1", protection, logger), IApiKeyStore;

/// <summary>Legt Zugangsdaten verschlüsselt als Datei ab.</summary>
internal abstract partial class ProtectedFile<T>(string path, string purpose, IDataProtectionProvider protection, ILogger logger)
    where T : class
{
    private readonly IDataProtector _protector = protection.CreateProtector(purpose);
    private readonly Lock _lock = new();
    private T? _cached;

    public T? Load()
    {
        lock (_lock)
        {
            if (_cached is not null || !File.Exists(path))
            {
                return _cached;
            }

            try
            {
                return _cached = JsonSerializer.Deserialize<T>(_protector.Unprotect(File.ReadAllBytes(path)));
            }
            catch (CryptographicException exception)
            {
                // Passiert nach einem Umzug ohne Schlüsselordner. Dann hilft nur eine neue Anmeldung.
                LogUnreadable(logger, exception);
                return null;
            }
        }
    }

    public void Save(T value)
    {
        lock (_lock)
        {
            var temporary = path + ".tmp";
            File.WriteAllBytes(temporary, _protector.Protect(JsonSerializer.SerializeToUtf8Bytes(value)));
            File.Move(temporary, path, overwrite: true);
            _cached = value;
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

    [LoggerMessage(LogLevel.Warning, "Die gespeicherten Zugangsdaten lassen sich nicht entschlüsseln.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception);
}
