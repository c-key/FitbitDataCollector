using System.Text.Json;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Die Suche nach unbekannten Feldern nennt Namen und niemals Werte.</summary>
public class GarminFieldsTests
{
    [Fact]
    public void Documented_fields_are_not_reported() =>
        Assert.Empty(Find("""[{"calendarDate":"2026-07-15","deepSleepSeconds":3600,"sleepNeed":{"actual":480}}]"""));

    [Fact]
    public void Undocumented_fields_are_reported_with_everything_below() =>
        Assert.Equal(
            [
                new ResponseField("[].sleepLevels", "Liste"),
                new ResponseField("[].sleepLevels[]", "Objekt"),
                new ResponseField("[].sleepLevels[].calendarDate", "Text oder leer"),
                new ResponseField("[].sleepLevels[].level", "Zahl"),
            ],
            Find("""[{"sleepLevels":[{"level":1,"calendarDate":"2026-07-15"},{"level":2,"calendarDate":null}]}]"""));

    [Theory]
    [InlineData("2026-07-15")]
    [InlineData("user12345678")]
    [InlineData("anna@example.com")]
    [InlineData("Mein Frühstück")]
    public void Names_that_could_be_values_are_hidden(string name) =>
        Assert.Equal([new ResponseField("<verdeckt>", "Ja/Nein")], Find($$"""{"{{name}}":true}"""));

    [Fact]
    public void No_value_reaches_the_result()
    {
        var fields = Find("""{"neu":{"text":"geheim","zahl":4711,"liste":["geheim",4711]},"userNote":"geheim"}""");

        Assert.DoesNotContain(fields, f => f.ToString().Contains("geheim", StringComparison.Ordinal) || f.ToString().Contains("4711", StringComparison.Ordinal));
    }

    [Fact]
    public void Every_response_of_the_catalog_can_be_inspected()
    {
        // Zum Vergleich zählt die Adresse, denn mehrere Datentypen lesen dieselbe Antwort.
        static string Address(GarminDataType type) => type.Path("a", "b") + type.DetailPath?.Invoke("c");
        var inspected = GarminDataTypeCatalog.All.Where(t => GarminFields.Documented.ContainsKey(t.Id)).Select(Address).ToList();

        Assert.Equal(GarminFields.Documented.Count, inspected.Distinct().Count());
        Assert.All(GarminDataTypeCatalog.All, type => Assert.Contains(Address(type), inspected));
    }

    private static IReadOnlyList<ResponseField> Find(string json)
    {
        using var document = JsonDocument.Parse(json);
        return GarminFields.FindUndocumented("sleep", document.RootElement);
    }
}
