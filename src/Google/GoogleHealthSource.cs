using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Google;

/// <remarks>https://developers.google.com/health/reference/rest/v4/users.dataTypes.dataPoints</remarks>
public sealed class GoogleHealthSource(HttpClient http, AccessTokenProvider tokens, TimeProvider time)
    : IHealthSource, ITrackSource
{
    private const int MaxPages = 1000;

    private static readonly Dictionary<string, GoogleDataType> TypesById =
        GoogleDataTypeCatalog.All.ToDictionary(t => t.Id);

    private readonly HealthApiClient _api = new(http, tokens, time, "error.message");

    /// <summary>Was Google liefern kann, auch ohne Konto.</summary>
    public static IReadOnlyList<DataType> Catalog { get; } = [.. GoogleDataTypeCatalog.All.Select(t => t.ToDomain())];

    public IReadOnlyList<DataType> DataTypes => Catalog;

    public Task<IReadOnlyList<DataType>> GetGrantedTypesAsync(CancellationToken cancellationToken)
    {
        // Google lässt den Nutzer einzelne Berechtigungen abwählen.
        var scopes = tokens.GrantedScopes;
        return Task.FromResult<IReadOnlyList<DataType>>([.. DataTypes.Where(t => scopes.Contains(TypesById[t.Id].Scope))]);
    }

    public Task<bool> IsGrantedAsync(CancellationToken cancellationToken) =>
        Task.FromResult(tokens.GrantedScopes.Contains(GoogleDataTypeCatalog.LocationScope));

    public async Task<IReadOnlyList<DataPoint>> FetchAsync(DataType type, DayRange range, CancellationToken cancellationToken)
    {
        var googleType = TypesById[type.Id];
        var points = new List<DataPoint>();
        string? pageToken = null;
        for (var page = 0; page < MaxPages; page++)
        {
            using var response = await _api.SendAsync(() => BuildRequest(googleType, range, pageToken), cancellationToken);
            using var json = await HealthApiClient.ReadJsonAsync(response, cancellationToken);
            var listName = googleType.Mode == FetchMode.DailyRollUp ? "rollupDataPoints" : "dataPoints";
            if (Find(json.RootElement, listName) is { ValueKind: JsonValueKind.Array } list)
            {
                foreach (var element in list.EnumerateArray())
                {
                    if (DataPointParser.Parse(googleType, element, time.LocalTimeZone) is { } point && range.Contains(point.Day))
                    {
                        points.Add(point);
                    }
                }
            }

            pageToken = Text(json.RootElement, "nextPageToken");
            if (string.IsNullOrEmpty(pageToken))
            {
                return points;
            }
        }

        throw new HealthSourceException($"Mehr als {MaxPages} Seiten in einem Abruf.");
    }

    public async Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken)
    {
        // Der Name kommt aus einer API-Antwort und landet im Pfad.
        var id = exerciseName[(exerciseName.LastIndexOf('/') + 1)..];
        var uri = $"https://health.googleapis.com/v4/users/me/dataTypes/exercise/dataPoints/{Uri.EscapeDataString(id)}:exportExerciseTcx?alt=media";
        using var response = await _api.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, uri), cancellationToken, HttpStatusCode.NotFound);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await response.Content.ReadAsStringAsync(cancellationToken);
    }

    internal static string BuildFilter(GoogleDataType type, DayRange range)
    {
        var start = Iso(range.Start);
        var end = Iso(range.End);
        var prefix = type.FilterPrefix;
        return type.Kind switch
        {
            // Ein Tag Vorlauf deckt jede Zeitzone ab, FetchAsync verwirft Punkte außerhalb des Zeitraums.
            PointKind.Electrocardiogram => $"{prefix}.interval.start_time >= \"{Iso(range.Start.AddDays(-1))}T00:00:00Z\"",
            PointKind.Sample => Between($"{prefix}.sample_time.civil_time"),
            PointKind.Daily => Between($"{prefix}.date"),
            PointKind.Sleep => Between($"{prefix}.interval.civil_end_time"),
            _ => Between($"{prefix}.interval.civil_start_time"),
        };

        string Between(string field) => $"{field} >= \"{start}\" AND {field} < \"{end}\"";
    }

    private static HttpRequestMessage BuildRequest(GoogleDataType type, DayRange range, string? pageToken)
    {
        var resource = $"https://health.googleapis.com/{type.ApiVersion}/users/me/dataTypes/{type.Id}/dataPoints";
        if (type.Mode == FetchMode.DailyRollUp)
        {
            var body = new Dictionary<string, object>
            {
                ["range"] = new { start = CivilDate(range.Start), end = CivilDate(range.End) },
                ["windowSizeDays"] = 1,
                ["pageSize"] = type.PageSize,
            };
            if (pageToken is not null)
            {
                body["pageToken"] = pageToken;
            }

            return new HttpRequestMessage(HttpMethod.Post, $"{resource}:dailyRollUp")
            {
                Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"),
            };
        }

        var method = type.Mode == FetchMode.Reconcile ? ":reconcile" : "";
        var uri = $"{resource}{method}?pageSize={type.PageSize}&filter={Uri.EscapeDataString(BuildFilter(type, range))}";
        return new HttpRequestMessage(
            HttpMethod.Get,
            pageToken is null ? uri : $"{uri}&pageToken={Uri.EscapeDataString(pageToken)}");
    }

    private static object CivilDate(DateOnly day) => new { date = new { year = day.Year, month = day.Month, day = day.Day } };

    private static string Iso(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
