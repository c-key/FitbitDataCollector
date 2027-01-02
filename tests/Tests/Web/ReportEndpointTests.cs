using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HealthDataCollector.Tests.Web;

public class ReportEndpointTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Demo_account_has_a_complete_report()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"));
        using var browser = app.CreateBrowser();

        var answer = await browser.GetFromJsonAsync<JsonElement>("/api/accounts/demo-1/report/week", Token);

        var start = answer.GetProperty("week").GetProperty("start").GetDateTime();
        Assert.Equal(DayOfWeek.Monday, start.DayOfWeek);
        Assert.Equal(7, answer.GetProperty("week").GetProperty("days").GetInt32());
        Assert.True(answer.GetProperty("lastWeek").GetDateTime() >= start);
    }

    [Theory]
    [InlineData("week?day=1999-12-31", HttpStatusCode.BadRequest)]
    [InlineData("week?day=9999-12-31", HttpStatusCode.BadRequest)]
    [InlineData("week?day=2000-01-01", HttpStatusCode.OK)]
    [InlineData("relations?days=90", HttpStatusCode.OK)]
    [InlineData("relations?days=2147483647", HttpStatusCode.OK)]
    [InlineData("relation?influence=x&outcome=y&nextDay=true&days=90", HttpStatusCode.NotFound)]
    [InlineData("weekdays?metric=x&days=-5", HttpStatusCode.NotFound)]
    public async Task Unknown_days_and_metrics_are_refused(string path, HttpStatusCode expected)
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"));
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync($"/api/accounts/demo-1/report/{path}", Token);

        Assert.Equal(expected, response.StatusCode);
    }
}
