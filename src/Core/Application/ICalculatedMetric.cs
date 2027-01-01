using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Core.Application;

/// <summary>Eine Messreihe, die ganz oder teilweise beim Lesen entsteht. Eine weitere kommt in die Liste in <see cref="PersonalizedQueries"/>.</summary>
internal interface ICalculatedMetric
{
    string Key { get; }

    string Group { get; }

    /// <summary>Die Messreihe, hinter der sie in der Liste steht.</summary>
    string BasedOn { get; }

    /// <returns>false, wenn die gespeicherten Werte unverändert gelten.</returns>
    bool Applies(PersonalSettings personal);

    Metric Describe(PersonalSettings personal);

    IReadOnlyList<DailyValue> GetDays(PersonalSettings personal, DayRange range, string? source);

    IEnumerable<ExportRow> Export(PersonalSettings personal, DayRange range, string? source);
}
