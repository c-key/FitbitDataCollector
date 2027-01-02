using System.Net;
using System.Text;

namespace HealthDataCollector.Tests;

internal sealed record RecordedRequest(HttpMethod Method, Uri Uri, string Body, string? BearerToken)
{
    public string Query => Uri.UnescapeDataString(Uri.Query);
}

/// <summary>Spielt Google oder Garmin nach: Antworten kommen der Reihe nach, Anfragen werden aufgezeichnet.</summary>
internal sealed class StubHttp : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    public List<RecordedRequest> Requests { get; } = [];

    public StubHttp Json(string json, HttpStatusCode status = HttpStatusCode.OK, Action<HttpResponseMessage>? adjust = null)
    {
        _responses.Enqueue(() =>
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            adjust?.Invoke(response);
            return response;
        });
        return this;
    }

    /// <summary>So liefert Garmin das Token: als reinen Text.</summary>
    public StubHttp Text(string text) => Json(text, adjust: r => r.Content.Headers.ContentType = new("text/plain"));

    public StubHttp Bytes(byte[] content) => Json("", adjust: r => r.Content = new ByteArrayContent(content));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Add(new RecordedRequest(request.Method, request.RequestUri!, body, request.Headers.Authorization?.Parameter));
        return _responses.TryDequeue(out var create)
            ? create()
            : throw new InvalidOperationException($"Unerwartete Anfrage: {request.RequestUri}");
    }
}
