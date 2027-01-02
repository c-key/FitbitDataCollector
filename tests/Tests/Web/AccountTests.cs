using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HealthDataCollector.Web;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;

namespace HealthDataCollector.Tests.Web;

public class AccountTests
{
    private const string Scope = "https://www.googleapis.com/auth/googlehealth.sleep.readonly";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_account_has_its_own_folder_and_database()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();

        var first = await AddAsync(browser, "Anna");
        var second = await AddAsync(browser, "Ben");

        Assert.NotEqual(first, second);
        Assert.True(File.Exists(Path.Combine(app.DataDirectory, "accounts", first, "health.db")));
        Assert.True(File.Exists(Path.Combine(app.DataDirectory, "accounts", second, "health.db")));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("anna")]
    [InlineData("zeile\numbruch")]
    public async Task Invalid_or_duplicate_names_are_refused(string name)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        await AddAsync(browser, "Anna");

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/accounts", new { name }, Token)).StatusCode);
    }

    [Fact]
    public async Task Path_in_the_name_stays_a_name()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();

        var id = await AddAsync(browser, "../../x");

        Assert.Matches("^[0-9a-f]{12}$", id);
        Assert.Equal([id], Directory.GetDirectories(Path.Combine(app.DataDirectory, "accounts")).Select(Path.GetFileName));
    }

    [Fact]
    public async Task Unknown_account_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync("/api/accounts/fremd/metrics", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/auth/login?account=fremd", Token)).StatusCode);
    }

    [Fact]
    public async Task Connecting_stores_the_token_encrypted()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");

        Assert.Equal($"/?account={id}&connected=1", await ConnectAsync(app, browser, id, "person-1"));

        var file = await File.ReadAllBytesAsync(Path.Combine(app.DataDirectory, "accounts", id, "google-token.bin"), Token);
        Assert.DoesNotContain("geheimes-refresh-token", Encoding.Latin1.GetString(file), StringComparison.Ordinal);
        Assert.Equal("geheimes-refresh-token", Reload(app, id));
    }

    [Fact]
    public async Task Same_google_account_cannot_feed_two_databases()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var anna = await AddAsync(browser, "Anna");
        var ben = await AddAsync(browser, "Ben");
        await ConnectAsync(app, browser, anna, "person-1");

        Assert.Equal("/?error=duplicate", await ConnectAsync(app, browser, ben, "person-1"));
        Assert.False(File.Exists(Path.Combine(app.DataDirectory, "accounts", ben, "google-token.bin")));
    }

    [Fact]
    public async Task Reconnecting_with_another_person_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        await ConnectAsync(app, browser, id, "person-1");

        Assert.Equal("/?error=mismatch", await ConnectAsync(app, browser, id, "person-2"));
    }

    [Fact]
    public async Task Callback_without_matching_state_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser, "Anna");
        await browser.GetAsync($"/auth/login?account={id}", Token);

        var response = await browser.GetAsync("/auth/callback?code=x&state=gefaelscht", Token);

        Assert.Equal("/?error=state", response.Headers.Location?.OriginalString);
        Assert.Empty(app.Google.Requests);
    }

    [Fact]
    public async Task Demo_accounts_show_different_data_and_never_call_google()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"), ("Collector:HistoryStart", DateTime.Now.AddDays(-3).ToString("yyyy-MM-dd", null)));
        using var browser = app.CreateBrowser();

        var first = await WaitForMetricAsync(browser, "demo-1", "resting_heart_rate");
        var second = await WaitForMetricAsync(browser, "demo-2", "resting_heart_rate");

        Assert.NotEqual(first, second);
        Assert.Empty(app.Google.Requests);
        Assert.False(Directory.Exists(Path.Combine(app.DataDirectory, "accounts")));
    }

    [Fact]
    public async Task Irregular_rhythm_is_listed()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"), ("Collector:HistoryStart", DateTime.Now.AddDays(-16).ToString("yyyy-MM-dd", null)));
        using var browser = app.CreateBrowser();
        await WaitForMetricAsync(browser, "demo-1", "irregular_rhythm_alerts");

        var list = await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/demo-1/rhythm?from=0&to={DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()}", Token);
        var found = list.EnumerateArray().First();

        Assert.Equal(5, found.GetProperty("windows").GetInt32());
        Assert.Equal(75 * 60, found.GetProperty("end").GetInt64() - found.GetProperty("start").GetInt64());
        Assert.InRange(found.GetProperty("lowestHeartRate").GetDouble(), 55, found.GetProperty("highestHeartRate").GetDouble());
    }

    [Fact]
    public async Task Ecg_is_listed_and_available_as_curve_and_csv()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"), ("Collector:HistoryStart", DateTime.Now.AddDays(-9).ToString("yyyy-MM-dd", null)));
        using var browser = app.CreateBrowser();
        await WaitForMetricAsync(browser, "demo-1", "ecg_heart_rate");

        var list = await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/demo-1/ecgs?from=0&to={DateTimeOffset.UtcNow.AddDays(1).ToUnixTimeSeconds()}", Token);
        var listed = list.EnumerateArray().First();
        var query = $"name={Uri.EscapeDataString(listed.GetProperty("name").GetString()!)}";
        var ecg = await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/demo-1/ecg?{query}", Token);
        var csv = await browser.GetStringAsync($"/api/accounts/demo-1/ecg.csv?{query}", Token);

        Assert.Equal(30, listed.GetProperty("seconds").GetDouble());
        Assert.Equal("SinusRhythm", ecg.GetProperty("result").GetString());
        Assert.Equal(7500, ecg.GetProperty("millivolts").GetArrayLength());
        Assert.StartsWith("seconds,millivolts\n0,", csv);
        Assert.Equal(7501, csv.TrimEnd().Split('\n').Length);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/accounts/demo-1/ecg?name=x", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await browser.GetAsync("/api/accounts/demo-1/ecg.csv?name=x", Token)).StatusCode);
    }

    [Theory]
    [InlineData("series?metric=steps&from=10&to=5")]
    [InlineData("series?metric=steps&from=-5&to=5")]
    [InlineData("sleep?from=0&to=99999999999999")]
    [InlineData("ecgs?from=10&to=5")]
    [InlineData("rhythm?from=10&to=5")]
    [InlineData("exercises?from=0&to=9223372036854775807")]
    public async Task Invalid_ranges_are_refused(string path)
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"), ("Collector:HistoryStart", "2100-01-01"));
        using var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync($"/api/accounts/demo-1/{path}", Token)).StatusCode);
    }

    private static async Task<string> AddAsync(HttpClient browser, string name)
    {
        var response = await browser.PostAsJsonAsync("/api/accounts", new { name }, Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;
    }

    /// <returns>Adresse, auf die der Rückruf weiterleitet.</returns>
    private static async Task<string?> ConnectAsync(CollectorApp app, HttpClient browser, string id, string person)
    {
        var login = await browser.GetAsync($"/auth/login?account={id}", Token);
        var query = QueryHelpers.ParseQuery(login.Headers.Location!.Query);
        Assert.Equal("http://localhost/auth/callback", query["redirect_uri"]);
        Assert.Equal("S256", query["code_challenge_method"]);

        app.Google
            .Json($$"""{"access_token":"a","refresh_token":"geheimes-refresh-token","expires_in":3600,"scope":"{{Scope}}"}""")
            .Json($$"""{"healthUserId":"{{person}}"}""");
        var callback = await browser.GetAsync($"/auth/callback?code=x&state={query["state"]}", Token);
        return callback.Headers.Location?.OriginalString;
    }

    /// <summary>Liest das Token über einen neuen Speicher, wie nach einem Neustart.</summary>
    private static string? Reload(CollectorApp app, string id) => ActivatorUtilities
        .CreateInstance<ProtectedTokenStore>(app.Services, Path.Combine(app.DataDirectory, "accounts", id, "google-token.bin"))
        .Load()?.RefreshToken;

    private static async Task<double> WaitForMetricAsync(HttpClient browser, string account, string key)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var metrics = await browser.GetFromJsonAsync<JsonElement>($"/api/accounts/{account}/metrics", Token);
            if (metrics.EnumerateArray().FirstOrDefault(m => m.GetProperty("key").GetString() == key) is { ValueKind: JsonValueKind.Object } metric)
            {
                return metric.GetProperty("lastDayValue").GetDouble();
            }

            await Task.Delay(100, Token);
        }

        throw new TimeoutException($"{account} liefert kein {key}.");
    }
}
