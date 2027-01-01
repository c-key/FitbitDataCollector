using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HealthDataCollector.Tests.Web;

public class ImportAndSettingsTests
{
    private const string Scale = "DATE,TIME,WEIGHT,BMI\n2026-07-01,07:30:00,80,25\n2026-07-02,07:30:00,81,26\n";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Imported_values_appear_as_metrics_with_their_source()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);

        var result = await ReadAsync(await ImportAsync(browser, path, Scale));

        Assert.Equal("openScale", result.GetProperty("source").GetString());
        Assert.Equal(4, result.GetProperty("values").GetInt32());
        Assert.Equal("2026-07-02", result.GetProperty("lastDay").GetString());
        var metrics = await browser.GetFromJsonAsync<JsonElement>($"{path}/metrics", Token);
        Assert.All(metrics.EnumerateArray(), m => Assert.Equal("openScale", m.GetProperty("source").GetString()));
        Assert.Equal(HttpStatusCode.NoContent, (await PreferAsync(browser, path, "openScale")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PreferAsync(browser, path, "Garmin")).StatusCode);
    }

    [Fact]
    public async Task Two_sources_appear_together_or_alone_and_notes_are_listed()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);
        await ImportAsync(browser, path, "DATE,TIME,WEIGHT,COMMENT\n2026-07-01,07:30:00,80,<b>müde</b>\n");
        var second = await ReadAsync(await ImportAsync(
            browser, path, "timestamp,comment,type,value1,value2,profile\n2026-07-01 08:00:00,,1,90,,a\n2026-07-02 08:00:00,abends,1,91,,a\n"));
        Assert.Equal(1, second.GetProperty("notes").GetInt32());

        var together = await SeriesAsync(browser, path, "weight");
        Assert.Equal([80, 91], together.GetProperty("value").EnumerateArray().Select(v => v.GetDouble()));
        Assert.Equal(["openScale", "MediLog"], together.GetProperty("sources").EnumerateArray().Select(v => v.GetString()!));
        Assert.Equal([0, 1], together.GetProperty("sourceIndex").EnumerateArray().Select(v => v.GetInt32()));
        var alone = await SeriesAsync(browser, path, "weight&source=MediLog");
        Assert.Equal([90, 91], alone.GetProperty("value").EnumerateArray().Select(v => v.GetDouble()));
        Assert.Empty(alone.GetProperty("sourceIndex").EnumerateArray());

        var csv = await browser.GetStringAsync($"{path}/export.csv?metric=weight&from=2026-07-01&to=2026-07-03", Token);
        Assert.Equal(["time,weight,source", "80,openScale", "91,MediLog"], csv.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select((l, i) => i == 0 ? l.Trim() : l.Trim()[(l.IndexOf(',', StringComparison.Ordinal) + 1)..]));

        var notes = await browser.GetFromJsonAsync<JsonElement>($"{path}/notes?from=1782864000&to=1783036800", Token);
        Assert.Equal(
            [("abends", "MediLog", "Gewicht"), ("<b>müde</b>", "openScale", "Gewicht")],
            notes.EnumerateArray().Select(n => (n.GetProperty("text").GetString()!, n.GetProperty("source").GetString()!, n.GetProperty("topic").GetString()!)));
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.GetAsync($"{path}/notes?from=5&to=1", Token)).StatusCode);
    }

    [Fact]
    public async Task Unknown_files_are_refused_with_a_reason()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);

        var unknown = await ImportAsync(browser, path, "a,b\n1,2\n");

        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Contains("openScale, MediLog, Periodical", (await ReadAsync(unknown)).GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(browser, path, "")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(browser, path, "DATE,TIME,WEIGHT\n")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync($"{path}/import", null, Token)).StatusCode);
    }

    [Fact]
    public async Task Several_persons_are_offered_for_choice()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);

        var result = await ReadAsync(await ImportAsync(
            browser, path, "timestamp,type,value1,value2,profile\n2026-07-01 08:00:00,2,120,80,a\n2026-07-01 08:00:00,2,140,90,b\n"));

        Assert.Equal(["a", "b"], result.GetProperty("profiles").EnumerateArray().Select(p => p.GetProperty("id").GetString()!));
    }

    [Fact]
    public async Task Bmi_scale_and_formula_reach_the_chart()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);
        await ImportAsync(browser, path, Scale);

        var standard = await SeriesAsync(browser, path, "bmi");
        Assert.Equal((18.5, 25, 30), Limits(standard));
        Assert.Equal(25, standard.GetProperty("value")[0].GetDouble());

        var saved = await SaveAsync(browser, path, new { heightCm = 196, bmiFormula = "Trefethen", bmiScale = "WhoAsia", limits = new { } });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var changed = await SeriesAsync(browser, path, "bmi");
        Assert.Equal((18.5, 23, 27.5), Limits(changed));
        Assert.Equal(23.214, changed.GetProperty("value")[0].GetDouble());
    }

    [Fact]
    public async Task Weight_is_judged_by_the_bmi_scale_unless_switched_off()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);
        await ImportAsync(browser, path, Scale);

        await SaveAsync(browser, path, new { heightCm = 180, limits = new { } });
        Assert.Equal((59.9, 81, 97.2), Limits(await SeriesAsync(browser, path, "weight")));

        await SaveAsync(browser, path, new { heightCm = 180, limits = new { weight = new { high = 85 } } });
        Assert.Equal(85, (await SeriesAsync(browser, path, "weight")).GetProperty("limits").GetProperty("high").GetDouble());

        await SaveAsync(browser, path, new { heightCm = 180, weightFromBmi = false, limits = new { } });
        Assert.Equal(JsonValueKind.Null, (await SeriesAsync(browser, path, "weight")).GetProperty("limits").GetProperty("high").ValueKind);
    }

    [Fact]
    public async Task Cycle_outlook_exists_only_with_cycles()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);
        await ImportAsync(browser, path, Scale);
        Assert.Equal(JsonValueKind.Null, (await browser.GetFromJsonAsync<JsonElement>($"{path}/cycle", Token)).GetProperty("outlook").ValueKind);

        await ImportAsync(browser, path, "date,temperature.value,bleeding.value,bleeding.exclude\n2026-06-01,,2,false\n2026-06-02,,2,false\n2026-06-29,,2,false\n");

        var outlook = (await browser.GetFromJsonAsync<JsonElement>($"{path}/cycle", Token)).GetProperty("outlook");
        Assert.Equal(28, outlook.GetProperty("statistics").GetProperty("averageLength").GetDouble());
        Assert.Equal(2, outlook.GetProperty("averageBleeding").GetDouble());
        Assert.Equal(24, (await SeriesAsync(browser, path, "cycle_length_actual")).GetProperty("limits").GetProperty("low").GetDouble());
    }

    [Fact]
    public async Task Own_limits_replace_the_ones_from_the_configuration()
    {
        await using var app = CollectorApp.Local(("Collector:Limits:weight:High", "90"), ("Collector:HeartRateZones:0", "100"));
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);
        await ImportAsync(browser, path, Scale);
        Assert.Equal(90, (await SeriesAsync(browser, path, "weight")).GetProperty("limits").GetProperty("high").GetDouble());

        await SaveAsync(browser, path, new
        {
            heartRateZones = new List<int> { 100 },
            limits = new { weight = new { high = (int?)null }, body_fat = new { high = 30 }, resting_heart_rate = new { high = 100 } },
        });

        Assert.Equal(JsonValueKind.Null, (await SeriesAsync(browser, path, "weight")).GetProperty("limits").GetProperty("high").ValueKind);
        var stored = (await browser.GetFromJsonAsync<JsonElement>($"{path}/settings", Token)).GetProperty("settings");
        // Der Ruhepuls gleicht der Vorgabe und wird deshalb nicht festgeschrieben.
        Assert.Equal(["body_fat", "weight"], stored.GetProperty("limits").EnumerateObject().Select(l => l.Name).Order());
        Assert.Equal(100, stored.GetProperty("heartRateZones")[0].GetDouble());
    }

    [Theory]
    [InlineData("""{"heightCm":20}""")]
    [InlineData("""{"birthYear":1700}""")]
    [InlineData("""{"bmiFormula":"Trefethen"}""")]
    [InlineData("""{"bmiScale":"Age"}""")]
    [InlineData("""{"bmiScale":"IotfGirls"}""")]
    [InlineData("""{"bmiScale":"Broca"}""")]
    [InlineData("""{"periodMethod":"Mond"}""")]
    [InlineData("""{"fertileMethod":"Mond"}""")]
    [InlineData("""{"lutealDays":40}""")]
    [InlineData("""{"heartRateZones":[120,100]}""")]
    [InlineData("""{"limits":{"weight":{"low":90,"high":80}}}""")]
    [InlineData("""{"limits":{"weight":null}}""")]
    [InlineData("""{"limits":{"unbekannt":{"high":80}}}""")]
    [InlineData("""{"limits":null}""")]
    public async Task Impossible_settings_are_refused(string json)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var path = await AddAsync(browser);

        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(browser, path, JsonSerializer.Deserialize<JsonElement>(json))).StatusCode);
    }

    [Theory]
    [InlineData("Collector:Limits:unbekannt:High", "1", "unbekannt")]
    [InlineData("Collector:Limits:blood_pressure_systolic:HighWarning", "150", "blood_pressure_systolic")]
    [InlineData("Collector:HeartRateZones:0", "-1", "HeartRateZones")]
    public async Task Mistakes_in_the_configuration_stop_the_start(string key, string value, string named)
    {
        await using var app = CollectorApp.Local((key, value));

        Assert.Contains(named, Assert.ThrowsAny<InvalidOperationException>(app.CreateBrowser).Message, StringComparison.Ordinal);
    }

    private static (double, double, double) Limits(JsonElement series)
    {
        var limits = series.GetProperty("limits");
        return (limits.GetProperty("low").GetDouble(), limits.GetProperty("highWarning").GetDouble(), limits.GetProperty("high").GetDouble());
    }

    private static async Task<string> AddAsync(HttpClient browser)
    {
        var response = await browser.PostAsJsonAsync("/api/accounts", new { name = "Erika" }, Token);
        return $"/api/accounts/{(await ReadAsync(response)).GetProperty("id").GetString()}";
    }

    private static async Task<HttpResponseMessage> ImportAsync(HttpClient browser, string path, string content)
    {
        using var form = new MultipartFormDataContent { { new StringContent(content), "file", "export.csv" } };
        return await browser.PostAsync($"{path}/import", form, Token);
    }

    private static Task<HttpResponseMessage> PreferAsync(HttpClient browser, string path, string source) =>
        browser.PutAsJsonAsync($"{path}/metrics/weight/source", new { source }, Token);

    private static Task<HttpResponseMessage> SaveAsync(HttpClient browser, string path, object settings) =>
        browser.PutAsJsonAsync($"{path}/settings", settings, Token);

    private static Task<JsonElement> SeriesAsync(HttpClient browser, string path, string metric)
    {
        var from = new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero).ToUnixTimeSeconds();
        return browser.GetFromJsonAsync<JsonElement>($"{path}/series?metric={metric}&from={from}&to={from + 172_800}", Token);
    }

    private static Task<JsonElement> ReadAsync(HttpResponseMessage response) => response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
