using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Sqlite;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.Data.Sqlite;
using NSubstitute;

namespace HealthDataCollector.Tests.Web;

public class DatabaseExportTests
{
    private const string Password = "zwölf-zeichen-und-mehr";

    private static readonly DataType Steps = new("steps", "Aktivität", 7, [new Metric("steps", "Schritte", "", Aggregation.Sum)]);
    private static readonly DataType Sleep = new("sleep", "Schlaf", 30, []);
    private static readonly DataType Exercise = new("exercise", "Training", 30, []);
    private static readonly DateTime Evening = new(2026, 6, 15, 23, 0, 0);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_password_the_download_is_a_complete_database()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser);

        var response = await DownloadAsync(browser, id, "");

        Assert.EndsWith(".db", response.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        Assert.Equal("Google", ReadSource(await response.Content.ReadAsByteArrayAsync(Token)));
    }

    [Fact]
    public async Task With_password_the_download_is_an_encrypted_zip()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser);

        var response = await DownloadAsync(browser, id, Password);
        var bytes = await response.Content.ReadAsByteArrayAsync(Token);

        Assert.EndsWith(".zip", response.Content.Headers.ContentDisposition?.FileName, StringComparison.Ordinal);
        using var zip = new ZipFile(new MemoryStream(bytes)) { Password = Password };
        var entry = zip.GetEntry("health.db");
        Assert.Equal(256, entry.AESKeySize);
        using var content = new MemoryStream();
        await zip.GetInputStream(entry).CopyToAsync(content, Token);
        Assert.Equal("Google", ReadSource(content.ToArray()));
        zip.Password = "ein-falsches-passwort";
        Assert.Throws<ZipException>(() => zip.GetInputStream(entry));
    }

    [Theory]
    [InlineData("")]
    [InlineData(Password)]
    public async Task No_copy_stays_on_the_server(string password)
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser);
        var folder = Path.Combine(app.DataDirectory, "accounts", id);
        var leftover = Path.Combine(folder, "export-nach-absturz.tmp");
        await File.WriteAllTextAsync(leftover, "", Token);

        using (var response = await DownloadAsync(browser, id, password))
        {
            await response.Content.ReadAsByteArrayAsync(Token);
        }

        Assert.Empty(Directory.EnumerateFiles(folder, "export-*"));
    }

    [Fact]
    public async Task Short_password_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(browser, id, "kurz")).StatusCode);
    }

    [Fact]
    public async Task Request_without_a_form_is_refused()
    {
        await using var app = CollectorApp.Local();
        using var browser = app.CreateBrowser();
        var id = await AddAsync(browser);

        Assert.Equal(HttpStatusCode.BadRequest, (await browser.PostAsync($"/api/accounts/{id}/database", null, Token)).StatusCode);
    }

    [Fact]
    public void Copy_contains_values_from_the_log_and_sessions_in_utc()
    {
        using var directory = new TemporaryDirectory();
        using var database = new HealthDatabase(Path.Combine(directory.Path, "health.db"), new SourceCatalog("Garmin", [Steps, Sleep, Exercise]));
        var archive = new SqliteHealthArchive(database);
        archive.ReplaceDays(Steps, [new DataPoint(Evening, Evening, Evening, 120, null, [new MetricValue("steps", 42)], null)]);
        archive.ReplaceDays(Sleep, [Session("schlaf"), Session("unlesbar")]);
        archive.ReplaceDays(Exercise, [Session("lauf"), Session("unlesbar")]);
        var records = Substitute.For<IRecordReader>();
        records.ReadSleep(Arg.Is<StoredRecord>(r => r.Json == "schlaf")).Returns(
            new SleepSession(Evening, Evening.AddHours(8), false, null, [new SleepStage(Evening, Evening.AddHours(1), SleepStageKind.Deep)]));
        records.ReadSleep(Arg.Is<StoredRecord>(r => r.Json == "unlesbar")).Returns((SleepSession?)null);
        records.ReadExercise(Arg.Is<StoredRecord>(r => r.Json == "lauf")).Returns(
            new ExerciseSession(Evening, "Laufen", null, null, null, null));
        records.ReadExercise(Arg.Is<StoredRecord>(r => r.Json == "unlesbar")).Returns((ExerciseSession?)null);
        var path = Path.Combine(directory.Path, "copy.db");

        new SqliteHealthExport(database, records).Write(path, "Garmin");

        using var copy = Open(path);
        var start = new DateTimeOffset(Evening, TimeSpan.FromHours(2)).ToUnixTimeSeconds();
        Assert.Equal("42", Read(copy, "SELECT CAST(value AS INTEGER) FROM sample"));
        Assert.Equal($"{start}|{start + 28_800}|120", Read(copy, "SELECT start_utc || '|' || end_utc || '|' || offset_min FROM export_sleep"));
        Assert.Equal($"{start}|{start + 3600}|Deep", Read(copy, "SELECT s.start_utc || '|' || s.end_utc || '|' || kind FROM export_sleep_stage s JOIN export_sleep e ON e.id = sleep_id"));
        Assert.Equal($"{start}|{start + 28_800}|120|Laufen", Read(copy, "SELECT start_utc || '|' || end_utc || '|' || offset_min || '|' || title FROM export_exercise"));
        Assert.Equal("delete", Read(copy, "PRAGMA journal_mode"));
    }

    private static DataPoint Session(string json) => new(Evening, Evening, Evening.AddHours(8), 120, json, [], json);

    private static string ReadSource(byte[] database)
    {
        Assert.Equal("SQLite format 3", Encoding.ASCII.GetString(database, 0, 15));
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "copy.db");
        File.WriteAllBytes(path, database);
        using var connection = Open(path);
        return Read(connection, "SELECT source FROM export_info");
    }

    private static SqliteConnection Open(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    private static string Read(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
#pragma warning disable CA2100 // Fester Text aus den Tests.
        command.CommandText = sql;
#pragma warning restore CA2100
        using var reader = command.ExecuteReader();
        Assert.True(reader.Read());
        var value = reader.GetValue(0).ToString()!;
        Assert.False(reader.Read());
        return value;
    }

    private static async Task<string> AddAsync(HttpClient browser)
    {
        var response = await browser.PostAsJsonAsync("/api/accounts", new { name = "Anna" }, Token);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetString()!;
    }

    private static async Task<HttpResponseMessage> DownloadAsync(HttpClient browser, string id, string password)
    {
        var response = await SendAsync(browser, id, password);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return response;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient browser, string id, string password)
    {
        using var form = new FormUrlEncodedContent([new("password", password)]);
        return await browser.PostAsync($"/api/accounts/{id}/database", form, Token);
    }
}
