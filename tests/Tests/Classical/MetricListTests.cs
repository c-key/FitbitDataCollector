using HealthDataCollector.Garmin;
using HealthDataCollector.Google;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Die Liste in der Dokumentation soll zu den Katalogen passen.</summary>
public class MetricListTests
{
    [Fact]
    public void Documentation_lists_every_metric_with_its_unit()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "docs")))
        {
            root = root.Parent ?? throw new DirectoryNotFoundException("docs");
        }

        var text = File.ReadAllText(Path.Combine(root.FullName, "docs", "messreihen.md"));
        var metrics = GoogleDataTypeCatalog.All.SelectMany(t => t.ToDomain().Metrics)
            .Concat(GarminDataTypeCatalog.All.SelectMany(t => t.ToDomain().Metrics));

        Assert.All(metrics, m => Assert.Contains($"| `{m.Key}` | {m.Label} | {m.Unit} |", text, StringComparison.Ordinal));
    }
}
