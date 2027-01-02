using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HealthDataCollector.Tests.Web;

public class ChartEndpointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("stack?from=0&to=86400", HttpStatusCode.BadRequest)]
    [InlineData("stack?metric=zone_light&from=86400&to=0", HttpStatusCode.BadRequest)]
    [InlineData("stack?metric=unknown&from=0&to=86400", HttpStatusCode.OK)]
    [InlineData("year?metric=steps&year=1999", HttpStatusCode.BadRequest)]
    [InlineData("year?metric=steps&year=9999", HttpStatusCode.BadRequest)]
    [InlineData("year?metric=unknown&year=2026", HttpStatusCode.OK)]
    [InlineData("series?metric=unknown&from=0&to=86400", HttpStatusCode.NotFound)]
    public async Task Invalid_ranges_are_refused(string path, HttpStatusCode expected)
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/api/accounts/demo-1/{path}", Token);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task Account_without_cycles_has_no_cycle_data()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"));
        using var browser = app.CreateBrowser();

        var answer = await browser.GetFromJsonAsync<JsonElement>("/api/accounts/demo-1/cycle", Token);

        Assert.Equal(JsonValueKind.Null, answer.GetProperty("outlook").ValueKind);
        Assert.Equal(JsonValueKind.Null, answer.GetProperty("history").ValueKind);
    }
}
