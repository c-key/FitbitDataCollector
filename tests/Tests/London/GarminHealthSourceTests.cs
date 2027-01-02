using System.IO.Compression;
using System.Buffers.Text;
using System.Net;
using System.Text;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;
using HealthDataCollector.Tests.Classical;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace HealthDataCollector.Tests.London;

/// <summary>Welche Anfragen gehen an Garmin, und wie reagiert der Adapter auf Antworten?</summary>
public sealed class GarminHealthSourceTests : IDisposable
{
    private static readonly DateOnly Day = new(2026, 7, 15);
    private static readonly DateTimeOffset Now = new(2026, 7, 20, 12, 0, 0, TimeSpan.Zero);

    private readonly StubHttp _http = new();
    private readonly HttpClient _client;
    private readonly FakeTimeProvider _time = new(Now);
    private readonly IApiKeyStore _store = Substitute.For<IApiKeyStore>();
    private readonly GarminTokenProvider _tokens;
    private readonly GarminHealthSource _source;

    public GarminHealthSourceTests()
    {
        _client = new HttpClient(_http);
        _store.Load().Returns("schluessel");
        _tokens = new GarminTokenProvider(_store, new GarminLoginClient(_client, _time), _time);
        _source = new GarminHealthSource(_client, _tokens, _time);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tokens.Dispose();
        _client.Dispose();
        _http.Dispose();
    }

    [Fact]
    public async Task Key_is_exchanged_once_for_several_requests()
    {
        Login("token-1").Json("{}").Json("{}");

        await FetchAsync("daily-activity", Day, 1);
        await FetchAsync("daily-vitals", Day, 1);

        Assert.Equal(["schluessel", "token-1", "token-1"], _http.Requests.Select(r => r.BearerToken));
    }

    [Fact]
    public async Task Ranges_are_sent_with_an_inclusive_end()
    {
        Login("token-1").Json("{}");

        await FetchAsync("daily-activity", Day, 7);

        Assert.Equal("/usersummary-service/v2/dailysummaries?startDate=2026-07-15&endDate=2026-07-21", _http.Requests[1].Uri.PathAndQuery);
    }

    [Fact]
    public async Task Curves_need_one_request_per_day()
    {
        Login("token-1").Json("{}").Json("{}");

        await FetchAsync("heart-rate", Day, 2);

        Assert.Equal(["?date=2026-07-15", "?date=2026-07-16"], _http.Requests.Skip(1).Select(r => r.Query));
    }

    [Fact]
    public async Task Cycle_is_skipped_when_first_and_last_day_are_empty()
    {
        Login("token-1").Json("{}", HttpStatusCode.NotFound).Json("{}");

        Assert.Empty(await FetchAsync("menstrual-cycle", Day, 30));

        Assert.Equal(["2026-07-15", "2026-08-13"], _http.Requests.Skip(1).Select(r => r.Uri.Segments[^1]));
    }

    [Fact]
    public async Task Cycle_days_in_between_are_fetched_once()
    {
        Login("token-1")
            .Json("{}")
            .Json("""{"daySummary":{"startDate":{"localDate":"2026-07-15"},"dayInCycle":4}}""")
            .Json("""{"daySummary":{"startDate":{"localDate":"2026-07-15"},"dayInCycle":2}}""")
            .Json("""{"daySummary":{"startDate":{"localDate":"2026-07-15"},"dayInCycle":3}}""");

        var points = await FetchAsync("menstrual-cycle", Day, 4);

        Assert.Equal([2, 3, 4], points.Select(p => p.Values[0].Value).Order());
        Assert.Equal(5, _http.Requests.Count);
    }

    [Fact]
    public async Task Inspection_of_a_training_reads_its_details()
    {
        Login("token-1").Json("""[{"activityId":7}]""").Json("""{"activityId":7,"neu":1}""");
        var type = _source.DataTypes.Single(t => t.Id == "exercise-details");

        var fields = await CompleteAsync(_source.FindUndocumentedFieldsAsync(type, Day, Token));

        Assert.Equal([new ResponseField("neu", "Zahl")], fields!);
        Assert.Equal("/activity-service/activity/7", _http.Requests[^1].Uri.AbsolutePath);
    }

    [Fact]
    public async Task Requests_keep_a_distance()
    {
        Login("token-1").Json("{}").Json("{}");

        var fetch = StartFetch("heart-rate", Day, 2);
        _time.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Equal(2, _http.Requests.Count);

        _time.Advance(TimeSpan.FromMilliseconds(1));
        await fetch;
        Assert.Equal(3, _http.Requests.Count);
    }

    [Fact]
    public async Task Limit_at_the_key_exchange_is_a_pause_and_not_a_wrong_key()
    {
        _http.Json("{}", HttpStatusCode.TooManyRequests, r => r.Headers.RetryAfter = new(TimeSpan.FromHours(2)));

        var exception = await Assert.ThrowsAsync<RetryLaterException>(() => FetchAsync("sleep", Day, 1));

        Assert.Equal(Now.AddHours(2), exception.RetryAt);
        Assert.False(_tokens.IsExpired);
    }

    [Fact]
    public async Task Curves_are_not_requested_for_days_garmin_does_not_offer()
    {
        Login("token-1").Json("{}");

        await FetchAsync("heart-rate", new DateOnly(2026, 6, 25), 6);
        Assert.Empty(_http.Requests);

        await FetchAsync("heart-rate", new DateOnly(2026, 6, 29), 3);
        Assert.Equal("?date=2026-07-01", _http.Requests[1].Query);
    }

    [Fact]
    public async Task Activities_are_read_page_by_page()
    {
        Login("token-1").Json(Activities(50)).Json(Activities(2));

        var points = await FetchAsync("exercise", Day, 1);

        Assert.Equal(52, points.Count);
        Assert.EndsWith("&start=50&limit=50", _http.Requests[2].Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Details_are_read_per_activity_and_a_deleted_one_is_skipped()
    {
        Login("token-1").Json(Activities(2)).Json("{}", HttpStatusCode.NotFound).Json("""
            {"activityId":2,"summaryDTO":{"startTimeGMT":"2026-07-15T10:00:00.0","startTimeLocal":"2026-07-15T12:00:00.0","recoveryHeartRate":31}}
            """);

        var point = Assert.Single(await FetchAsync("exercise-details", Day, 1));

        Assert.Equal(["/activity-service/activity/1", "/activity-service/activity/2"], _http.Requests.Skip(2).Select(r => r.Uri.PathAndQuery));
        Assert.Equal(new MetricValue("exercise_heart_rate_recovery", 31), Assert.Single(point.Values));
    }

    [Fact]
    public async Task Endless_pages_are_an_error()
    {
        Login("token-1");
        for (var i = 0; i < 1000; i++)
        {
            _http.Json(Activities(50));
        }

        await Assert.ThrowsAsync<HealthSourceException>(() => FetchAsync("exercise", Day, 1));
    }

    [Fact]
    public async Task Empty_answer_means_no_data()
    {
        Login("token-1").Json("");

        Assert.Empty(await FetchAsync("heart-rate-variability", Day, 1));
    }

    [Fact]
    public async Task Points_outside_the_range_are_dropped()
    {
        Login("token-1").Json("""
            {"data":[{"calendarDate":"2026-07-15","movement":{"steps":{"value":1}}},{"calendarDate":"2026-07-16","movement":{"steps":{"value":2}}}]}
            """);

        Assert.Single(await FetchAsync("daily-activity", Day, 1));
    }

    [Fact]
    public async Task Token_is_exchanged_again_before_it_expires()
    {
        Login(Jwt(Now.AddHours(24))).Json("{}");
        await FetchAsync("daily-activity", Day, 1);
        _time.Advance(TimeSpan.FromHours(23));
        _http.Json("{}");
        await FetchAsync("daily-activity", Day, 1);
        Assert.Equal(3, _http.Requests.Count);

        _time.Advance(TimeSpan.FromMinutes(59));
        Login("token-2").Json("{}");
        await FetchAsync("daily-activity", Day, 1);

        Assert.Equal("token-2", _http.Requests[^1].BearerToken);
    }

    [Theory]
    [InlineData("token-ohne-punkte")]
    [InlineData("a.b.c")]
    [InlineData("a.YWJj.c")]
    public async Task Token_without_readable_expiry_is_used_for_an_hour(string token)
    {
        Login(token);

        var result = await new GarminLoginClient(_client, _time).ExchangeAsync("schluessel", Token);

        Assert.Equal(Now.AddHours(1), result.ExpiresAt);
        Assert.DoesNotContain(token, result.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>Wartung</html>")]
    public async Task Answer_without_a_token_is_an_outage(string answer)
    {
        _http.Text(answer);

        await Assert.ThrowsAsync<HealthSourceException>(() => FetchAsync("sleep", Day, 1));

        Assert.False(_tokens.IsExpired);
    }

    [Fact]
    public async Task User_id_is_searched_on_earlier_days()
    {
        _http.Json("").Json("{}").Json("""{"userProfileId":12345678901}""");

        var id = await new GarminLoginClient(_client, _time).GetUserIdAsync(new GarminToken("token-1", Now.AddHours(1)), Token);

        Assert.Equal("12345678901", id);
        Assert.Equal(3, _http.Requests.Select(r => r.Query).Distinct().Count());
    }

    [Fact]
    public async Task Missing_user_id_ends_the_search_after_a_week()
    {
        for (var i = 0; i < 7; i++)
        {
            _http.Json("{}");
        }

        await Assert.ThrowsAsync<HealthSourceException>(() =>
            new GarminLoginClient(_client, _time).GetUserIdAsync(new GarminToken("token-1", Now.AddHours(1)), Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task Refused_key_requires_a_new_one(HttpStatusCode status)
    {
        _http.Json("{}", status);

        await Assert.ThrowsAsync<ReauthorizationRequiredException>(() => FetchAsync("sleep", Day, 1));

        Assert.True(_tokens.IsExpired);
        _store.DidNotReceive().Delete();
    }

    [Fact]
    public async Task Block_page_is_an_outage_and_not_a_wrong_key()
    {
        _http.Json("<html>", HttpStatusCode.Forbidden, r => r.Content.Headers.ContentType = new("text/html"));

        await Assert.ThrowsAsync<HttpRequestException>(() => FetchAsync("sleep", Day, 1));

        Assert.False(_tokens.IsExpired);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_offered()
    {
        Assert.Equal(_source.DataTypes, await _source.GetGrantedTypesAsync(Token));
        _store.Load().Returns((string?)null);

        Assert.Empty(await _source.GetGrantedTypesAsync(Token));
        await Assert.ThrowsAsync<ReauthorizationRequiredException>(() => FetchAsync("sleep", Day, 1));
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task Disconnecting_deletes_the_key_but_cannot_revoke_it()
    {
        Assert.False(await _tokens.DisconnectAsync(Token));

        _store.Received(1).Delete();
        Assert.Empty(_http.Requests);
    }

    [Fact]
    public async Task A_new_key_ends_the_expired_state()
    {
        _http.Json("{}", HttpStatusCode.Unauthorized);
        await Assert.ThrowsAsync<ReauthorizationRequiredException>(() => FetchAsync("sleep", Day, 1));

        _tokens.Accept("neuer-schluessel", new GarminToken("token-2", Now.AddHours(24)));
        _http.Json("{}");
        await FetchAsync("sleep", Day, 1);

        _store.Received(1).Save("neuer-schluessel");
        Assert.False(_tokens.IsExpired);
        Assert.Equal("token-2", _http.Requests[^1].BearerToken);
    }

    [Fact]
    public async Task The_expired_state_ends_when_the_key_works_again_or_is_deleted()
    {
        _http.Json("{}", HttpStatusCode.Unauthorized);
        await Assert.ThrowsAsync<ReauthorizationRequiredException>(() => FetchAsync("sleep", Day, 1));
        Login("token-1").Json("{}");
        await FetchAsync("sleep", Day, 1);
        Assert.False(_tokens.IsExpired);

        await _tokens.DisconnectAsync(Token);
        Assert.False(_tokens.IsExpired);

        // Das Token ist mit gelöscht, der nächste Abruf tauscht neu.
        Login("token-2").Json("{}");
        await FetchAsync("sleep", Day, 1);
        Assert.Equal("token-2", _http.Requests[^1].BearerToken);
    }

    [Fact]
    public async Task Track_from_the_watch_becomes_a_tcx_document()
    {
        Login("token-1").Bytes(Zip("1.fit", FitFileTests.Run()));

        var track = TcxDocument.Read((await FetchTrackAsync("1"))!);

        Assert.True(await _source.IsGrantedAsync(Token));
        Assert.Equal("/download-service/files/activity/1", _http.Requests[1].Uri.PathAndQuery);
        Assert.Equal([(140.0, 120.0), (null, 121.0)], track.Select(p => (p.HeartRate, p.Altitude!.Value)));
    }

    [Fact]
    public async Task Missing_or_uploaded_files_have_no_track()
    {
        Login("token-1").Json("{}", HttpStatusCode.NotFound).Bytes([]).Bytes(Zip("1.gpx", [1, 2, 3]));

        Assert.Null(await FetchTrackAsync("1"));
        Assert.Null(await FetchTrackAsync("1"));
        Assert.Null(await FetchTrackAsync("1"));
    }

    [Fact]
    public async Task Broken_files_are_reported_with_the_training()
    {
        Login("token-1").Bytes([1, 2, 3]).Bytes(Zip("1.fit", [1, 2, 3]));

        await Assert.ThrowsAsync<UnreadableTrackException>(() => FetchTrackAsync("77"));
        var error = await Assert.ThrowsAsync<UnreadableTrackException>(() => FetchTrackAsync("77"));

        Assert.Equal("Die Datei zu Training 77 ist nicht lesbar. Keine FIT-Datei.", error.Message);
    }

    private static byte[] Zip(string name, byte[] content)
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create))
        {
            using var entry = archive.CreateEntry(name).Open();
            entry.Write(content);
        }

        return buffer.ToArray();
    }

    private StubHttp Login(string token) => _http.Text($"{token}\n");

    private static string Jwt(DateTimeOffset expiresAt) =>
        $"a.{Base64Url.EncodeToString(Encoding.UTF8.GetBytes($$"""{"exp":{{expiresAt.ToUnixTimeSeconds()}}}"""))}.c";

    private static string Activities(int count) =>
        $"[{string.Join(',', Enumerable.Range(1, count).Select(i => $$"""{"activityId":{{i}},"startTimeGMT":"2026-07-15 10:00:00","duration":60}"""))}]";

    /// <summary>Stellt die Uhr vor, solange der Adapter den Abstand zwischen zwei Anfragen abwartet.</summary>
    private async Task<IReadOnlyList<DataPoint>> FetchAsync(string typeId, DateOnly start, int days) =>
        await CompleteAsync(StartFetch(typeId, start, days));

    private Task<string?> FetchTrackAsync(string name) => CompleteAsync(_source.FetchTrackAsync(name, Token));

    /// <summary>Lässt die Uhr laufen, bis alle Mindestabstände vorbei sind.</summary>
    private async Task<T> CompleteAsync<T>(Task<T> fetch)
    {
        while (!fetch.IsCompleted)
        {
            _time.Advance(TimeSpan.FromMilliseconds(300));
            await Task.Yield();
        }

        return await fetch;
    }

    private Task<IReadOnlyList<DataPoint>> StartFetch(string typeId, DateOnly start, int days) =>
        _source.FetchAsync(_source.DataTypes.Single(t => t.Id == typeId), new DayRange(start, start.AddDays(days)), Token);
}
