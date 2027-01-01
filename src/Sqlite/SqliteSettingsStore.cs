using System.Text.Json;
using System.Text.Json.Serialization;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Sqlite;

/// <summary>Liegt in der Datenbank des Kontos, damit eine Sicherung die Angaben mitnimmt.</summary>
public sealed class SqliteSettingsStore(HealthDatabase database) : ISettingsStore
{
    private const string Key = "personal";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    public PersonalSettings Load()
    {
        using var connection = database.Open();
        return connection.Scalar<string>("SELECT value FROM setting WHERE key = $key", ("$key", Key)) is { } json
            ? JsonSerializer.Deserialize<PersonalSettings>(json, Json) ?? new PersonalSettings()
            : new PersonalSettings();
    }

    public void Save(PersonalSettings settings)
    {
        using var connection = database.Open();
        connection.Execute(
            "INSERT INTO setting (key, value) VALUES ($key, $value) ON CONFLICT (key) DO UPDATE SET value = excluded.value",
            null,
            ("$key", Key),
            ("$value", JsonSerializer.Serialize(settings, Json)));
    }
}
