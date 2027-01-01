using HealthDataCollector.Garmin;
using HealthDataCollector.Google;
using HealthDataCollector.Import;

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
        var metrics = GoogleHealthSource.Catalog.Concat(GarminHealthSource.Catalog)
            .Concat(HealthFileImporter.BuiltIn.SelectMany(f => f.Catalog.DataTypes))
            .SelectMany(t => t.Metrics);

        Assert.All(metrics, m => Assert.Contains($"| `{m.Key}` | {m.Label} | {m.Unit} |", text, StringComparison.Ordinal));
    }
}
