using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>Die persönlichen Angaben eines Kontos.</summary>
public interface ISettingsStore
{
    /// <summary>Die Vorgaben, solange nichts gespeichert ist.</summary>
    PersonalSettings Load();

    void Save(PersonalSettings settings);
}
