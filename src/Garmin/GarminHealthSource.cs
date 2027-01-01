using System.Globalization;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;

namespace HealthDataCollector.Garmin;

/// <remarks>https://developer.garmin.com/connect-personal-api</remarks>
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
            using var response = await _api.SendAsync(() => new HttpRequestMessage(HttpMethod.Get, GarminLoginClient.Host + uri), cancellationToken);

            // Ohne Daten antwortet Garmin auch mit einem leeren Inhalt.
            await response.Content.LoadIntoBufferAsync(cancellationToken);
            if (response.Content.Headers.ContentLength == 0)
            {
                return;
            }

            using var json = await HealthApiClient.ReadJsonAsync(response, cancellationToken);
            points.AddRange(type.Read(type, json.RootElement, time.LocalTimeZone));
            if (type.PageSize == 0 || json.RootElement.ValueKind != JsonValueKind.Array || json.RootElement.GetArrayLength() < type.PageSize)
            {
                return;
            }
        }

        throw new HealthSourceException($"Mehr als {MaxPages} Seiten in einem Abruf.");
    }

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
