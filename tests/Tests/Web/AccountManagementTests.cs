using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Web;
using Microsoft.Extensions.DependencyInjection;

namespace HealthDataCollector.Tests.Web;

/// <summary>Umbenennen, löschen, neu laden und sichern.</summary>
public sealed class AccountManagementTests : IAsyncLifetime
{
    private const string AnnasPassword = "annas-passwort-1";

    private readonly TemporaryDirectory _backups = new();
    private readonly CollectorApp _app;
    private HttpClient _admin = null!;
    private string _anna = "";

    public AccountManagementTests() => _app = new CollectorApp(
        IPAddress.Parse("192.168.1.10"),
        ("Collector:Password", CollectorApp.Password),
        ("Collector:Backup:Directory", _backups.Path),
        ("Collector:Backup:Keep", "2"));

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string AnnasFolder => Path.Combine(_app.DataDirectory, "accounts", _anna);

    private string AnnasBackups => Path.Combine(_backups.Path, _anna);

    public async ValueTask InitializeAsync()
    {
        _admin = _app.CreateBrowser();
        await LoginAsync(_admin, null, CollectorApp.Password);
        _anna = await AddAsync("Anna");
        (await PostAsync(_admin, "password", new { password = AnnasPassword })).EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        _admin.Dispose();
        await _app.DisposeAsync();
        _backups.Dispose();
    }

    [Fact]
    public async Task Renamed_account_signs_in_with_the_new_name()
    {
        await AddAsync("Ben");

        Assert.Equal(HttpStatusCode.BadRequest, await RenameAsync(_admin, "ben"));
        Assert.Equal(HttpStatusCode.BadRequest, await RenameAsync(_admin, " "));
        Assert.Equal(HttpStatusCode.NoContent, await RenameAsync(_admin, "ANNA"));
        Assert.Equal(HttpStatusCode.NoContent, await RenameAsync(_admin, " Anna Muster "));

        using var browser = _app.CreateBrowser();
        Assert.Equal(HttpStatusCode.Unauthorized, await LoginAsync(browser, "Anna", AnnasPassword));
        Assert.Equal(HttpStatusCode.NoContent, await LoginAsync(browser, "Anna Muster", AnnasPassword));
        Assert.Contains("Anna Muster", await File.ReadAllTextAsync(Path.Combine(AnnasFolder, "account.json"), Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Account_login_can_neither_rename_nor_delete()
    {
        using var anna = _app.CreateBrowser();
        await LoginAsync(anna, "Anna", AnnasPassword);

        Assert.Equal(HttpStatusCode.Forbidden, await RenameAsync(anna, "Cora"));
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(anna, "delete", new { name = "Anna" })).StatusCode);
        Assert.True(Directory.Exists(AnnasFolder));
    }

    [Fact]
    public async Task Deleting_needs_the_name_and_removes_files_and_session()
    {
        using var anna = _app.CreateBrowser();
        await LoginAsync(anna, "Anna", AnnasPassword);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(_admin, "storage/backup")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(_admin, "delete", new { name = "anna" })).StatusCode);
        Assert.True(Directory.Exists(AnnasFolder));

        var result = await PostAsync(_admin, "delete", new { name = "Anna" });

        Assert.Equal(HttpStatusCode.OK, result.StatusCode);
        Assert.True((await result.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("filesDeleted").GetBoolean());
        Assert.False(Directory.Exists(AnnasFolder));
        Assert.Single(Directory.GetFiles(AnnasBackups, "*.db"));
        Assert.Equal(HttpStatusCode.Unauthorized, (await anna.GetAsync("/api/accounts", Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(_admin, "delete", new { name = "Anna" })).StatusCode);
        Assert.NotEqual(_anna, await AddAsync("Anna"));
    }

    [Fact]
    public async Task Deleting_with_backups_leaves_foreign_files_alone()
    {
        await PostAsync(_admin, "storage/backup");
        var foreign = Path.Combine(AnnasBackups, "health-notizen.db");
        await File.WriteAllTextAsync(foreign, "eigene Datei", Token);

        await PostAsync(_admin, "delete", new { name = "Anna", withBackups = true });

        Assert.Equal([foreign], Directory.GetFiles(AnnasBackups));
    }

    [Fact]
    public async Task Backup_keeps_the_newest_copies_and_contains_no_credentials()
    {
        Directory.CreateDirectory(AnnasBackups);
        foreach (var day in new[] { "2026-01-01", "2026-01-08", "2026-01-15" })
        {
            await File.WriteAllTextAsync(Path.Combine(AnnasBackups, $"health-{day}.db"), "alt", Token);
        }

        await PostAsync(_admin, "storage/backup");

        var today = $"health-{DateTime.Now:yyyy-MM-dd}.db";
        Assert.Equal(["account.json", "health-2026-01-15.db", today], Directory.GetFiles(AnnasBackups).Select(f => Path.GetFileName(f)!).Order());
        var state = await _admin.GetFromJsonAsync<JsonElement>(Url("storage/backup"), Token);
        Assert.Equal(["2026-01-15"], state.GetProperty("copies").EnumerateArray().Skip(1).Select(c => c.GetProperty("day").GetString()));
        Assert.Equal(AnnasBackups, state.GetProperty("directory").GetString());
    }

    [Fact]
    public async Task Copied_back_backup_is_a_working_account()
    {
        Archive.SaveTrack("lauf", "<tcx/>");
        await PostAsync(_admin, "storage/backup");
        await using var other = new CollectorApp(IPAddress.Loopback);
        var folder = Directory.CreateDirectory(Path.Combine(other.DataDirectory, "accounts", _anna)).FullName;
        File.Copy(Path.Combine(AnnasBackups, "account.json"), Path.Combine(folder, "account.json"));
        File.Copy(Directory.GetFiles(AnnasBackups, "*.db").Single(), Path.Combine(folder, "health.db"));

        using var browser = other.CreateBrowser();

        Assert.Equal("<tcx/>", await browser.GetStringAsync(Url("track?name=lauf"), Token));
    }

    [Fact]
    public async Task Path_of_the_backups_is_for_the_admin_only()
    {
        using var anna = _app.CreateBrowser();
        await LoginAsync(anna, "Anna", AnnasPassword);

        var state = await anna.GetFromJsonAsync<JsonElement>(Url("storage/backup"), Token);

        Assert.True(state.GetProperty("enabled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, state.GetProperty("directory").ValueKind);
    }

    [Fact]
    public async Task Days_can_be_requested_again_once_at_a_time()
    {
        Assert.Equal(HttpStatusCode.BadRequest, await ReloadAsync("2026-02-01", "2026-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, await ReloadAsync("2026-01-01", "2199-01-01"));
        Assert.Equal(HttpStatusCode.BadRequest, await ReloadAsync("2026-01-01", "2026-02-01", "unbekannt"));
        Assert.Equal(HttpStatusCode.Accepted, await ReloadAsync("2026-01-01", "2026-02-01", "steps"));
        Assert.Equal(HttpStatusCode.Conflict, await ReloadAsync("2026-01-01", "2026-02-01"));
    }

    [Fact]
    public async Task Track_shape_contains_no_coordinates()
    {
        var start = new DateTimeOffset(2026, 7, 15, 16, 0, 0, TimeSpan.Zero);
        Archive.SaveTrack("lauf", TcxDocument.Write([new(start, 48.5, 11.25, 500, 120, 0), new(start.AddMinutes(1), 48.501, 11.25, 510, 130, 111)], "Running"));
        Archive.SaveTrack("kaputt", "<tcx");

        var shape = await _admin.GetStringAsync(Url("track/shape?name=lauf"), Token);

        Assert.Contains("\"y\":111.3", shape, StringComparison.Ordinal);
        Assert.DoesNotContain("48.5", shape, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync(Url("track/shape?name=fehlt"), Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync(Url("track/shape?name=kaputt"), Token)).StatusCode);
    }

    [Fact]
    public async Task Interrupted_deletion_ends_at_the_next_start()
    {
        await using var app = CollectorApp.Local();
        var folder = Directory.CreateDirectory(Path.Combine(app.DataDirectory, "accounts", "rest")).FullName;
        await File.WriteAllTextAsync(Path.Combine(folder, "account.deleted"), "", Token);

        using var browser = app.CreateBrowser();

        Assert.Equal(0, (await browser.GetFromJsonAsync<JsonElement>("/api/accounts", Token)).GetProperty("accounts").GetArrayLength());
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task Demo_accounts_stay_as_they_are()
    {
        await using var app = CollectorApp.Local(("Collector:Demo", "true"));
        using var browser = app.CreateBrowser();

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PutAsJsonAsync("/api/accounts/demo-1", new { name = "x" }, Token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsJsonAsync("/api/accounts/demo-1/delete", new { name = "Demo 1" }, Token)).StatusCode);
    }

    [Theory]
    [InlineData("data", 7, 4)]
    [InlineData("data/accounts/x", 7, 4)]
    [InlineData("backup", 0, 4)]
    [InlineData("backup", 7, 0)]
    public void Unsafe_backup_settings_are_refused(string directory, int days, int keep)
    {
        var options = new CollectorOptions
        {
            DataDirectory = Path.Combine(_backups.Path, "data"),
            Backup = new BackupOptions { Directory = Path.Combine(_backups.Path, directory), IntervalDays = days, Keep = keep },
        };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    private Core.Ports.IHealthArchive Archive => _app.Services.GetRequiredService<AccountRegistry>().Find(_anna)!.Archive;

    private string Url(string path) => $"/api/accounts/{_anna}/{path}";

    private Task<HttpResponseMessage> PostAsync(HttpClient browser, string path, object? body = null) =>
        browser.PostAsJsonAsync(Url(path), body ?? new { }, Token);

    private async Task<HttpStatusCode> ReloadAsync(string from, string to, string? dataType = null) =>
        (await PostAsync(_admin, "reload", new { from, to, dataType })).StatusCode;

    private async Task<HttpStatusCode> RenameAsync(HttpClient browser, string name) =>
        (await browser.PutAsJsonAsync($"/api/accounts/{_anna}", new { name }, Token)).StatusCode;

    private async Task<string> AddAsync(string name)
    {
        var response = await _admin.PostAsJsonAsync("/api/accounts", new { name }, Token);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;
    }

    private static async Task<HttpStatusCode> LoginAsync(HttpClient browser, string? name, string password) =>
        (await browser.PostAsJsonAsync("/login", new { name, password }, Token)).StatusCode;
}
