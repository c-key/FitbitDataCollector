using System.Globalization;
using System.Net;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;

namespace HealthDataCollector.Garmin;

/// <remarks>https://developer.garmin.com/gc-developer-program/personal/personal-api</remarks>
public sealed class GarminHealthSource(HttpClient http, GarminTokenProvider tokens, TimeProvider time) : IHealthSource, ITrackSource
{
    private const int MaxPages = 1000;

    private static readonly Dictionary<string, GarminDataType> TypesById = GarminDataTypeCatalog.All.ToDictionary(t => t.Id);

    /// <summary>Garmin nennt keine Grenze. Mit diesem Abstand liefen in einer fremden Messung 300 Anfragen ohne Drosselung durch.</summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(0.3);

    private readonly HealthApiClient _api = new(http, tokens, time, "message", MinInterval);

    public IReadOnlyList<DataType> DataTypes { get; } = [.. GarminDataTypeCatalog.All.Select(t => t.ToDomain())];

    /// <summary>Ein Schlüssel gilt immer für alle Datentypen.</summary>
    public Task<IReadOnlyList<DataType>> GetGrantedTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(tokens.HasKey ? DataTypes : []);

    /// <summary>Garmin liefert Strecken nur als FIT-Datei in einem ZIP-Archiv, das liest der Collector nicht.</summary>
    public Task<bool> IsGrantedAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken) => Task.FromResult<string?>(null);

    public async Task<IReadOnlyList<DataPoint>> FetchAsync(DataType type, DayRange range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        var garminType = TypesById[type.Id];
        var start = range.Start > garminType.Since ? range.Start : garminType.Since;
        var points = new List<DataPoint>();
        while (start < range.End)
        {
            var end = garminType.OneDayPerRequest ? start.AddDays(1) : range.End;
            await FetchRangeAsync(garminType, start, end.AddDays(-1), points, cancellationToken);
            start = end;
        }

        return [.. points.Where(p => range.Contains(p.Day))];
    }

    private async Task FetchRangeAsync(
        GarminDataType type, DateOnly first, DateOnly last, List<DataPoint> points, CancellationToken cancellationToken)
    {
        var path = type.Path(Iso(first), Iso(last));
        for (var page = 0; page < MaxPages; page++)
        {
            var uri = type.PageSize == 0 ? path : $"{path}&start={page * type.PageSize}&limit={type.PageSize}";
            using var json = await GetAsync(uri, accepted: null, cancellationToken);
            if (json is null)
            {
                return;
            }

            if (type.DetailPath is null)
            {
                points.AddRange(type.Read(type, json.RootElement, time.LocalTimeZone));
            }
            else
            {
                await FetchDetailsAsync(type, type.DetailPath, json.RootElement, points, cancellationToken);
            }

            if (type.PageSize == 0 || json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() < type.PageSize)
            {
                return;
            }
        }

        throw new HealthSourceException($"Mehr als {MaxPages} Seiten in einem Abruf.");
    }

    private async Task FetchDetailsAsync(
        GarminDataType type, Func<string, string> detailPath, JsonElement list, List<DataPoint> points, CancellationToken cancellationToken)
    {
        foreach (var id in GarminParser.List(list, "").Select(GarminParser.ActivityId).OfType<string>())
        {
            // Ein inzwischen gelöschtes Training darf die übrigen nicht aufhalten.
            using var json = await GetAsync(detailPath(id), HttpStatusCode.NotFound, cancellationToken);
            if (json is not null)
            {
                points.AddRange(type.Read(type, json.RootElement, time.LocalTimeZone));
            }
        }
    }

    /// <returns>null, wenn Garmin keine Daten hat. Dann kommt auch ein leerer Inhalt.</returns>
    private async Task<JsonDocument?> GetAsync(string uri, HttpStatusCode? accepted, CancellationToken cancellationToken)
    {
        using var response = await _api.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, GarminLoginClient.Host + uri), cancellationToken, accepted);
        await response.Content.LoadIntoBufferAsync(cancellationToken);
        return !response.IsSuccessStatusCode || response.Content.Headers.ContentLength == 0
            ? null
            : await HealthApiClient.ReadJsonAsync(response, cancellationToken);
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
