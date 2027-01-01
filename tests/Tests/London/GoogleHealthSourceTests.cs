using System.Net;
using System.Net.Http.Headers;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Google;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace HealthDataCollector.Tests.London;

/// <summary>Welche Anfragen gehen an Google, und wie reagiert der Adapter auf Antworten?</summary>
public sealed class GoogleHealthSourceTests : IDisposable
{
    private static readonly DayRange Range = new(new DateOnly(2026, 6, 15), new DateOnly(2026, 6, 16));
    private static readonly DateTimeOffset Now = new(2026, 6, 16, 12, 0, 0, TimeSpan.Zero);

    private readonly StubHttp _http = new();
    private readonly HttpClient _client;
    private readonly FakeTimeProvider _time = new(Now) { AutoAdvanceAmount = TimeSpan.Zero };
    private readonly ITokenStore _store = Substitute.For<ITokenStore>();
    private readonly AccessTokenProvider _tokens;
    private readonly GoogleHealthSource _source;

    public GoogleHealthSourceTests()
    {
        _client = new HttpClient(_http);
        StoreToken("token-1", Now.AddHours(1));
        _store.When(s => s.Save(Arg.Any<OAuthToken>())).Do(call => _store.Load().Returns(call.Arg<OAuthToken>()));
        var options = new GoogleOptions { ClientId = "client", ClientSecret = "secret" };
        _tokens = new AccessTokenProvider(_store, new GoogleOAuthClient(_client, options, _time), _time);
        _source = new GoogleHealthSource(_client, _tokens, _time);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _tokens.Dispose();
        _client.Dispose();
        _http.Dispose();
    }

    [Fact]
    public async Task Pages_are_followed_until_the_end()
    {
        _http.Json($$"""{"dataPoints":[{{Heart("10:00", 60)}}],"nextPageToken":"a/b"}""").Json($$"""{"dataPoints":[{{Heart("11:00", 70)}}]}""");

        var points = await FetchAsync("heart-rate");

        Assert.Equal([60, 70], points.Select(p => p.Values[0].Value));
        Assert.Contains("pageToken=a%2Fb", _http.Requests[1].Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_requested_days_are_asked_for()
    {
        _http.Json("{}");

        await FetchAsync("heart-rate");

        var request = Assert.Single(_http.Requests);
        Assert.Equal("/v4/users/me/dataTypes/heart-rate/dataPoints:reconcile", request.Uri.AbsolutePath);
        Assert.Contains(
            "heart_rate.sample_time.civil_time >= \"2026-06-15\" AND heart_rate.sample_time.civil_time < \"2026-06-16\"",
            request.Query,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("steps", "/v4/users/me/dataTypes/steps/dataPoints:reconcile", "steps.interval.civil_start_time >= \"2026-06-15\" AND steps.interval.civil_start_time < \"2026-06-16\"")]
    [InlineData("sleep", "/v4/users/me/dataTypes/sleep/dataPoints:reconcile", "sleep.interval.civil_end_time >= \"2026-06-15\" AND sleep.interval.civil_end_time < \"2026-06-16\"")]
    [InlineData("daily-vo2-max", "/v4/users/me/dataTypes/daily-vo2-max/dataPoints:reconcile", "daily_vo2_max.date >= \"2026-06-15\" AND daily_vo2_max.date < \"2026-06-16\"")]
    [InlineData("electrocardiogram", "/v4/users/me/dataTypes/electrocardiogram/dataPoints", "electrocardiogram.interval.start_time >= \"2026-06-14T00:00:00Z\"")]
    [InlineData("speed", "/v4beta/users/me/dataTypes/speed/dataPoints:reconcile", "speed.sample_time.civil_time >= \"2026-06-15\" AND speed.sample_time.civil_time < \"2026-06-16\"")]
    public async Task Each_kind_of_type_has_its_own_address_and_filter(string typeId, string path, string filter)
    {
        _http.Json("{}");

        await FetchAsync(typeId);

        var request = Assert.Single(_http.Requests);
        Assert.Equal(path, request.Uri.AbsolutePath);
        Assert.EndsWith($"&filter={filter}", request.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Daily_rollup_sends_range_and_page_in_the_body()
    {
        const string point = """{"civilStartTime":{"date":{"year":2026,"month":6,"day":15}},"totalCalories":{"kcalSum":2100}}""";
        _http.Json($$"""{"rollupDataPoints":[{{point}}],"nextPageToken":"a/b"}""").Json("{}");

        var points = await FetchAsync("total-calories");

        Assert.Equal(2100, Assert.Single(points).Values[0].Value);
        const string body = """
            {"range":{"start":{"date":{"year":2026,"month":6,"day":15}},"end":{"date":{"year":2026,"month":6,"day":16}}},"windowSizeDays":1,"pageSize":14
            """;
        Assert.Equal([$"{body}}}", $$"""{{body}},"pageToken":"a/b"}"""], _http.Requests.Select(r => r.Body));
    }

    [Theory]
    [InlineData(500)]
    [InlineData(503)]
    public async Task Server_errors_are_repeated_until_the_fifth_attempt(int status)
    {
        for (var i = 0; i < 5; i++)
        {
            _http.Json("<html>", (HttpStatusCode)status);
        }

        var fetch = FetchAsync("heart-rate");
        for (var i = 0; i < 5; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(2));
        }

        var exception = await Assert.ThrowsAsync<HealthSourceException>(() => fetch);
        Assert.Equal($"HTTP {status}", exception.Message);
        Assert.Equal(5, _http.Requests.Count);
    }

    [Fact]
    public async Task Answer_that_is_not_json_is_reported()
    {
        _http.Json("<html>");

        await Assert.ThrowsAsync<HealthSourceException>(() => FetchAsync("heart-rate"));
    }

    [Fact]
    public async Task Points_outside_the_range_are_dropped()
    {
        _http.Json($$"""{"dataPoints":[{{Heart("10:00", 60)}},{{Heart("10:00", 70, "2026-06-16")}}]}""");

        Assert.Single(await FetchAsync("heart-rate"));
    }

    [Fact]
    public async Task Calories_come_from_the_daily_rollup()
    {
        _http.Json("{}");

        await FetchAsync("total-calories");

        var request = Assert.Single(_http.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.EndsWith(":dailyRollUp", request.Uri.AbsolutePath, StringComparison.Ordinal);
        Assert.Contains("\"windowSizeDays\":1", request.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rate_limit_waits_as_long_as_google_asks()
    {
        _http.Json("{}", HttpStatusCode.TooManyRequests, r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30))).Json("{}");

        var fetch = FetchAsync("heart-rate");
        _time.Advance(TimeSpan.FromSeconds(29));
        Assert.Single(_http.Requests);
        _time.Advance(TimeSpan.FromSeconds(1));
        await fetch;

        Assert.Equal(2, _http.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Long_pause_is_not_shortened(HttpStatusCode status)
    {
        _http.Json("{}", status, r => r.Headers.RetryAfter = new RetryConditionHeaderValue(Now.AddHours(5)));

        var exception = await Assert.ThrowsAsync<RetryLaterException>(() => FetchAsync("heart-rate"));

        Assert.Equal(Now.AddHours(5), exception.RetryAt);
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task Limit_without_a_duration_means_a_pause_after_the_fifth_attempt()
    {
        for (var i = 0; i < 5; i++)
        {
            _http.Json("{}", HttpStatusCode.TooManyRequests);
        }

        var fetch = FetchAsync("heart-rate");
        for (var i = 0; i < 4; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(2));
        }

        var exception = await Assert.ThrowsAsync<RetryLaterException>(() => fetch);
        Assert.Equal(_time.GetUtcNow().AddMinutes(15), exception.RetryAt);
        Assert.Equal(5, _http.Requests.Count);
    }

    [Fact]
    public async Task Limit_while_renewing_the_token_is_a_pause()
    {
        StoreToken("token-1", Now.AddSeconds(30));
        _http.Json("{}", HttpStatusCode.TooManyRequests);

        await Assert.ThrowsAsync<RetryLaterException>(() => FetchAsync("heart-rate"));

        Assert.False(_tokens.IsExpired);
    }

    [Fact]
    public async Task Rejected_request_is_not_repeated_and_names_the_reason()
    {
        _http.Json("""{"error":{"message":"Scope fehlt"}}""", HttpStatusCode.Forbidden);

        var exception = await Assert.ThrowsAsync<HealthSourceException>(() => FetchAsync("heart-rate"));

        Assert.Equal("HTTP 403 Scope fehlt", exception.Message);
        Assert.Single(_http.Requests);
    }

    [Fact]
    public async Task Expiring_token_is_renewed_before_the_request()
    {
        StoreToken("token-1", Now.AddSeconds(30));
        _http.Json("""{"access_token":"token-2","expires_in":3600}""").Json("{}");

        await FetchAsync("heart-rate");

        Assert.Equal("token-2", _http.Requests[1].BearerToken);
        // Google schickt beim Erneuern kein neues Refresh-Token, das alte muss erhalten bleiben.
        _store.Received(1).Save(Arg.Is<OAuthToken>(t => t.AccessToken == "token-2" && t.RefreshToken == "refresh"));
    }

    [Fact]
    public async Task Rejected_token_is_renewed_once()
    {
        _http.Json("{}", HttpStatusCode.Unauthorized).Json("""{"access_token":"token-2","expires_in":3600}""").Json("{}", HttpStatusCode.Unauthorized);

        await Assert.ThrowsAsync<HealthSourceException>(() => FetchAsync("heart-rate"));

        Assert.Equal(3, _http.Requests.Count);
    }

    [Fact]
    public async Task Expired_refresh_token_requires_a_new_login()
    {
        StoreToken("token-1", Now.AddHours(-1));
        _http.Json("""{"error":"invalid_grant"}""", HttpStatusCode.BadRequest);

        await Assert.ThrowsAsync<ReauthorizationRequiredException>(() => FetchAsync("heart-rate"));

        Assert.True(_tokens.IsExpired);
        _store.DidNotReceive().Delete();
    }

    [Fact]
    public async Task Only_granted_types_are_offered()
    {
        var types = await _source.GetGrantedTypesAsync(Token);

        Assert.Equal(["sleep"], types.Select(t => t.Id));
    }

    [Fact]
    public async Task Track_is_returned_unchanged()
    {
        _http.Json("<tcx/>");

        Assert.Equal("<tcx/>", await _source.FetchTrackAsync("users/me/dataTypes/exercise/dataPoints/x", Token));
    }

    [Fact]
    public async Task Missing_track_is_not_an_error()
    {
        _http.Json("{}", HttpStatusCode.NotFound);

        Assert.Null(await _source.FetchTrackAsync("users/me/dataTypes/exercise/dataPoints/../x", Token));
        Assert.EndsWith("/dataPoints/x:exportExerciseTcx", _http.Requests[0].Uri.AbsolutePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Disconnecting_deletes_the_token_even_if_google_refuses()
    {
        _http.Json("{}", HttpStatusCode.BadRequest);

        Assert.False(await _tokens.DisconnectAsync(Token));
        _store.Received(1).Delete();
    }

    private static string Heart(string time, int value, string day = "2026-06-15") =>
        $$$"""{"heartRate":{"sampleTime":{"physicalTime":"{{{day}}}T{{{time}}}:00Z"},"beatsPerMinute":"{{{value}}}"}}""";

    private Task<IReadOnlyList<DataPoint>> FetchAsync(string typeId) =>
        _source.FetchAsync(_source.DataTypes.Single(t => t.Id == typeId), Range, Token);

    private void StoreToken(string accessToken, DateTimeOffset expiresAt) => _store.Load().Returns(
        new OAuthToken(accessToken, "refresh", expiresAt, ["https://www.googleapis.com/auth/googlehealth.sleep.readonly"]));
}
