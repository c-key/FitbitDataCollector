using System.Net;
using System.Net.Http.Json;

namespace HealthDataCollector.Tests.Web;

public class AccessControlTests
{
    private static readonly IPAddress Lan = IPAddress.Parse("192.168.1.10");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_password_requests_from_the_network_are_refused()
    {
        await using var app = new CollectorApp(Lan);
        using var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync("/api/accounts", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await browser.GetAsync("/", Token)).StatusCode);
    }

    [Theory]
    [InlineData("GET", "/api/accounts")]
    [InlineData("POST", "/api/accounts")]
    [InlineData("GET", "/api/accounts/x/status")]
    [InlineData("GET", "/api/accounts/x/export.csv?metric=steps&from=2026-01-01&to=2026-02-01")]
    [InlineData("POST", "/api/accounts/x/disconnect")]
    [InlineData("POST", "/api/accounts/x/database")]
    [InlineData("GET", "/api/accounts/x/storage")]
    [InlineData("POST", "/api/accounts/x/storage/check")]
    [InlineData("POST", "/api/accounts/x/storage/compact")]
    [InlineData("GET", "/auth/login?account=x")]
    public async Task With_password_everything_needs_a_login(string method, string path)
    {
        await using var app = new CollectorApp(Lan, ("Collector:Password", CollectorApp.Password));
        using var browser = app.CreateBrowser();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.SendAsync(request, Token)).StatusCode);
    }

    [Fact]
    public async Task Correct_password_opens_the_api_until_logout()
    {
        await using var app = new CollectorApp(Lan, ("Collector:Password", CollectorApp.Password));
        using var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(browser, "falsch")).StatusCode);
        var login = await LoginAsync(browser, CollectorApp.Password);
        Assert.Equal(HttpStatusCode.NoContent, login.StatusCode);
        var cookie = Assert.Single(login.Headers.GetValues("Set-Cookie"));
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await browser.GetAsync("/api/accounts", Token)).StatusCode);

        await browser.PostAsync("/logout", null, Token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/accounts", Token)).StatusCode);
    }

    [Fact]
    public async Task Guessing_passwords_is_slowed_down()
    {
        await using var app = new CollectorApp(Lan, ("Collector:Password", CollectorApp.Password));
        using var browser = app.CreateBrowser();
        for (var i = 0; i < 10; i++)
        {
            await LoginAsync(browser, "falsch");
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await LoginAsync(browser, CollectorApp.Password)).StatusCode);
    }

    [Theory]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Sec-Fetch-Site", "cross-site")]
    [InlineData("Sec-Fetch-Site", "same-site")]
    public async Task Other_websites_cannot_trigger_changes(string header, string value)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/accounts") { Content = JsonContent.Create(new { name = "Eva" }) };
        request.Headers.Add(header, value);

        Assert.Equal(HttpStatusCode.Forbidden, (await browser.SendAsync(request, Token)).StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/accounts", "same-origin", HttpStatusCode.OK)]
    [InlineData("POST", "/api/accounts", "none", HttpStatusCode.OK)]
    // Google leitet nach der Anmeldung von einer fremden Seite hierher zurück.
    [InlineData("GET", "/auth/callback?code=x&state=y", "cross-site", HttpStatusCode.Redirect)]
    public async Task Own_pages_and_the_return_from_google_are_allowed(string method, string path, string fetchSite, HttpStatusCode expected)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("Sec-Fetch-Site", fetchSite);
        request.Content = method == "POST" ? JsonContent.Create(new { name = "Eva" }) : null;

        Assert.Equal(expected, (await browser.SendAsync(request, Token)).StatusCode);
    }

    [Fact]
    public async Task Unknown_host_names_are_refused()
    {
        // Schützt vor DNS-Rebinding: Eine fremde Domain, die auf 127.0.0.1 zeigt, kommt nicht an die Daten.
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/accounts");
        request.Headers.Host = "evil.example";

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.SendAsync(request, Token)).StatusCode);
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/api/accounts")]
    public async Task Every_response_has_security_headers(string path)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();

        var response = await browser.GetAsync(path, Token);

        Assert.StartsWith("default-src 'self'", Assert.Single(response.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Opener-Policy")));
        Assert.Equal("same-origin", Assert.Single(response.Headers.GetValues("Cross-Origin-Resource-Policy")));
        Assert.True(response.Headers.CacheControl?.NoStore);
    }

    [Fact]
    public async Task Short_password_prevents_the_start()
    {
        await using var app = CollectorApp.Local(("Collector:Password", "kurz"));

        Assert.Throws<InvalidOperationException>(app.CreateBrowser);
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient browser, string password) =>
        browser.PostAsJsonAsync("/login", new { password }, Token);
}
