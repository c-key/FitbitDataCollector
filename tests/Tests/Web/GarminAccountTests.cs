using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HealthDataCollector.Web;
using Microsoft.Extensions.DependencyInjection;

namespace HealthDataCollector.Tests.Web;

public class GarminAccountTests
{
    private const string Key = "geheimer-schluessel";

    /// <summary>So viele Antworten fragt die Feldprüfung höchstens ab.</summary>
    private const int GarminTypes = 20;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Connecting_stores_the_key_encrypted()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");

        Assert.Equal(HttpStatusCode.NoContent, (await ConnectAsync(app, browser, id, 1)).StatusCode);

        var path = Path.Combine(app.DataDirectory, "accounts", id, "garmin-key.bin");
        Assert.DoesNotContain(Key, Encoding.Latin1.GetString(await File.ReadAllBytesAsync(path, Token)), StringComparison.Ordinal);
        Assert.Equal(Key, ActivatorUtilities.CreateInstance<ProtectedApiKeyStore>(app.Services, path).Load());
        Assert.Empty(app.Google.Requests);
    }

    [Fact]
    public async Task Account_names_its_source()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        await AddAsync(browser, "Anna");

        var overview = await browser.GetFromJsonAsync<JsonElement>("/api/accounts", Token);

        Assert.Equal("Garmin", overview.GetProperty("accounts")[0].GetProperty("source").GetString());
    }

    [Fact]
    public async Task Garmin_account_cannot_start_a_google_login()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");

        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync($"/auth/login?account={id}", Token)).StatusCode);
    }

    [Fact]
    public async Task Same_garmin_account_cannot_feed_two_databases()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var anna = await AddAsync(browser, "Anna");
        var ben = await AddAsync(browser, "Ben");
        await ConnectAsync(app, browser, anna, 1);

        var refused = await ConnectAsync(app, browser, ben, 1);

        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("schon mit einem anderen Konto", await refused.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(app.DataDirectory, "accounts", ben, "garmin-key.bin")));
    }

    [Fact]
    public async Task Key_of_another_person_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        await ConnectAsync(app, browser, id, 1);

        Assert.Equal(HttpStatusCode.BadRequest, (await ConnectAsync(app, browser, id, 2)).StatusCode);
    }

    [Theory]
    [InlineData("")]
    [InlineData("zeile\numbruch")]
    [InlineData("schlüssel")]
    public async Task Malformed_key_never_reaches_garmin(string key)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendKeyAsync(browser, id, key)).StatusCode);
        Assert.Empty(app.Garmin.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.BadGateway)]
    public async Task Failed_exchange_is_explained(HttpStatusCode garmin, HttpStatusCode expected)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        app.Garmin.Json("{}", garmin);

        var response = await SendKeyAsync(browser, id, Key);

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains("Garmin", await response.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Failure_names_the_step_and_the_reason_but_no_secret()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        app.Garmin.Text("geheimes-token").Json("geheime-antwort", HttpStatusCode.ServiceUnavailable);

        var answer = await (await SendKeyAsync(browser, id, Key)).Content.ReadFromJsonAsync<JsonElement>(Token);

        Assert.Equal("Garmin hat nicht wie erwartet geantwortet. Kennung abfragen: HTTP 503", answer.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Google_account_takes_no_garmin_key()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna", "Google");

        Assert.Equal(HttpStatusCode.BadRequest, (await SendKeyAsync(browser, id, Key)).StatusCode);
        Assert.Empty(app.Garmin.Requests);
    }

    [Fact]
    public async Task Limit_is_shown_and_a_manual_run_asks_nothing()
    {
        await using var app = CollectorApp.Local(("Collector:HistoryStart", "2026-01-01"));
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        app.Garmin.Text("a").Json("""{"userProfileId":1}""")
            .Json("{}", HttpStatusCode.TooManyRequests, r => r.Headers.RetryAfter = new(TimeSpan.FromHours(2)));
        await SendKeyAsync(browser, id, Key);

        var limited = await WaitForRunAsync(browser, id, run => run.GetProperty("outcome").GetString() == "RetryLater");
        Assert.InRange(limited.GetProperty("retryAt").GetDateTimeOffset(), DateTimeOffset.UtcNow.AddMinutes(118), DateTimeOffset.UtcNow.AddHours(2));

        (await browser.PostAsync($"/api/accounts/{id}/sync", null, Token)).EnsureSuccessStatusCode();
        var at = limited.GetProperty("at").GetDateTimeOffset();
        var manual = await WaitForRunAsync(browser, id, run => run.GetProperty("at").GetDateTimeOffset() > at);

        Assert.Equal("RetryLater", manual.GetProperty("outcome").GetString());
        Assert.Equal(3, app.Garmin.Requests.Count);
    }

    [Fact]
    public async Task Field_check_names_fields_without_values()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        await ConnectAsync(app, browser, id, 1);
        await WaitForRunAsync(browser, id, run => run.GetProperty("outcome").GetString() == "Completed");
        for (var i = 0; i < GarminTypes; i++)
        {
            app.Garmin.Json("""{"neuesFeld":"geheim"}""");
        }

        var response = await browser.PostAsync($"/api/accounts/{id}/fields", null, Token);

        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("neuesFeld", text, StringComparison.Ordinal);
        Assert.DoesNotContain("geheim", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Google")]
    [InlineData("Garmin")]
    public async Task Field_check_needs_a_connected_garmin_account(string source)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna", source);

        Assert.Equal(HttpStatusCode.Conflict, (await browser.PostAsync($"/api/accounts/{id}/fields", null, Token)).StatusCode);
        Assert.Empty(app.Garmin.Requests);
    }

    private static async Task<JsonElement> WaitForRunAsync(HttpClient browser, string id, Func<JsonElement, bool> expected)
    {
        for (var i = 0; i < 200; i++)
        {
            var run = (await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/{id}/status", Token)).GetProperty("lastRun");
            if (run.ValueKind == JsonValueKind.Object && expected(run))
            {
                return run;
            }

            await Task.Delay(50, Token);
        }

        throw new TimeoutException("Der erwartete Lauf ist ausgeblieben.");
    }

    private static async Task<string> AddAsync(HttpClient browser, string name, string source = "Garmin")
    {
        var response = await browser.PostAsJsonAsync("/api/accounts", new { name, source }, Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;
    }

    private static Task<HttpResponseMessage> ConnectAsync(CollectorApp app, HttpClient browser, string id, int person)
    {
        app.Garmin.Text("a").Json($$"""{"userProfileId":{{person}}}""");
        return SendKeyAsync(browser, id, Key);
    }

    private static Task<HttpResponseMessage> SendKeyAsync(HttpClient browser, string id, string key) =>
        browser.PostAsJsonAsync($"/api/accounts/{id}/garmin-key", new { key }, Token);
}
