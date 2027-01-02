using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HealthDataCollector.Tests.Web;

/// <summary>Der Verwalter sieht alle Konten, ein Kontozugang nur das eigene.</summary>
public sealed class AccountAccessTests : IAsyncLifetime
{
    private const string AnnasPassword = "annas-passwort-1";

    private readonly CollectorApp _app = new(IPAddress.Parse("192.168.1.10"), ("Collector:Password", CollectorApp.Password));
    private HttpClient _admin = null!;
    private string _anna = "";
    private string _ben = "";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _admin = await LoginAsync(null, CollectorApp.Password);
        _anna = await AddAsync("Anna");
        _ben = await AddAsync("Ben");
        (await SetPasswordAsync(_admin, _anna, AnnasPassword)).EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task Account_login_lists_only_its_own_account()
    {
        using var anna = await LoginAsync(" anna ", AnnasPassword);

        var info = await anna.GetFromJsonAsync<JsonElement>("/api/accounts", Token);

        Assert.False(info.GetProperty("isAdmin").GetBoolean());
        Assert.Equal([_anna], info.GetProperty("accounts").EnumerateArray().Select(a => a.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await anna.GetAsync($"/api/accounts/{_anna}/metrics", Token)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "status")]
    [InlineData("GET", "metrics")]
    [InlineData("GET", "cadences")]
    [InlineData("GET", "series?metric=steps&from=0&to=100")]
    [InlineData("GET", "sleep?from=0&to=100")]
    [InlineData("GET", "exercises?from=0&to=100")]
    [InlineData("GET", "track?name=x")]
    [InlineData("GET", "ecgs?from=0&to=100")]
    [InlineData("GET", "rhythm?from=0&to=100")]
    [InlineData("GET", "ecg?name=x")]
    [InlineData("GET", "ecg.csv?name=x")]
    [InlineData("GET", "track/shape?name=x")]
    [InlineData("GET", "storage/backup")]
    [InlineData("POST", "storage/backup")]
    [InlineData("GET", "export.csv?metric=steps&from=2026-01-01&to=2026-02-01")]
    [InlineData("POST", "sync")]
    [InlineData("POST", "disconnect")]
    [InlineData("DELETE", "password")]
    public async Task Foreign_account_looks_like_an_unknown_one(string method, string path)
    {
        using var anna = await LoginAsync("Anna", AnnasPassword);

        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(anna, method, $"/api/accounts/{_ben}/{path}"));
        Assert.Equal(HttpStatusCode.BadRequest, await SendAsync(anna, method, $"/api/accounts/unbekannt/{path}"));
    }

    [Fact]
    public async Task Account_login_cannot_manage_accounts()
    {
        using var anna = await LoginAsync("Anna", AnnasPassword);

        Assert.Equal(HttpStatusCode.Forbidden, (await anna.PostAsJsonAsync("/api/accounts", new { name = "Cora" }, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, await SendAsync(anna, "DELETE", $"/api/accounts/{_anna}/password"));
        Assert.Equal(HttpStatusCode.BadRequest, (await SetPasswordAsync(anna, _ben, "uebernommen-123")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anna.GetAsync($"/auth/login?account={_ben}", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await anna.GetAsync($"/auth/login?account={_anna}", Token)).StatusCode);
    }

    [Theory]
    [InlineData("Anna", CollectorApp.Password)]
    [InlineData("Anna", "falsch")]
    [InlineData("Anna", null)]
    [InlineData("Ben", "")]
    [InlineData("Ben", CollectorApp.Password)]
    [InlineData("Niemand", AnnasPassword)]
    [InlineData("", AnnasPassword)]
    public async Task Wrong_combination_is_refused(string name, string? password)
    {
        using var browser = _app.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.PostAsJsonAsync("/login", new { name, password }, Token)).StatusCode);
    }

    [Fact]
    public async Task Changing_the_password_ends_other_sessions()
    {
        using var phone = await LoginAsync("Anna", AnnasPassword);
        using var laptop = await LoginAsync("Anna", AnnasPassword);

        Assert.Equal(HttpStatusCode.NoContent, (await SetPasswordAsync(laptop, _anna, "annas-passwort-2")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await laptop.GetAsync("/api/accounts", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await phone.GetAsync("/api/accounts", Token)).StatusCode);
    }

    [Fact]
    public async Task Admin_can_lock_an_account_out()
    {
        using var anna = await LoginAsync("Anna", AnnasPassword);

        Assert.Equal(HttpStatusCode.NoContent, await SendAsync(_admin, "DELETE", $"/api/accounts/{_anna}/password"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await anna.GetAsync("/api/accounts", Token)).StatusCode);
    }

    [Fact]
    public async Task Password_is_stored_as_a_hash_and_needs_a_minimum_length()
    {
        Assert.Equal(HttpStatusCode.BadRequest, (await SetPasswordAsync(_admin, _ben, "kurz")).StatusCode);

        var profile = await File.ReadAllTextAsync(Path.Combine(_app.DataDirectory, "accounts", _anna, "account.json"), Token);
        Assert.DoesNotContain(AnnasPassword, profile, StringComparison.Ordinal);
    }

    private async Task<HttpClient> LoginAsync(string? name, string password)
    {
        var browser = _app.CreateBrowser();
        (await browser.PostAsJsonAsync("/login", new { name, password }, Token)).EnsureSuccessStatusCode();
        return browser;
    }

    private async Task<string> AddAsync(string name)
    {
        var response = await _admin.PostAsJsonAsync("/api/accounts", new { name }, Token);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;
    }

    private static Task<HttpResponseMessage> SetPasswordAsync(HttpClient browser, string account, string password) =>
        browser.PostAsJsonAsync($"/api/accounts/{account}/password", new { password }, Token);

    private static async Task<HttpStatusCode> SendAsync(HttpClient browser, string method, string path)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        return (await browser.SendAsync(request, Token)).StatusCode;
    }
}
