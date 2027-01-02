using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;

namespace HealthDataCollector.Garmin;

/// <remarks>https://developer.garmin.com/gc-developer-program/personal/personal-api</remarks>
public sealed class GarminHealthSource(HttpClient http, GarminTokenProvider tokens, TimeProvider time) : IHealthSource, ITrackSource, IFieldInspector
{
    private const int MaxPages = 1000;

    /// <summary>Ein ganzer Tag im Sekundentakt braucht etwa 10 MB.</summary>
    private const int MaxTrackBytes = 100_000_000;

    private static readonly Dictionary<string, GarminDataType> TypesById = GarminDataTypeCatalog.All.ToDictionary(t => t.Id);

    /// <summary>Garmin nennt keine Grenze. Mit diesem Abstand liefen in einer fremden Messung 300 Anfragen ohne Drosselung durch.</summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(0.3);

    private readonly HealthApiClient _api = new(http, tokens, time, "message", MinInterval);

    /// <summary>Was Garmin liefern kann, auch ohne Konto.</summary>
    public static IReadOnlyList<DataType> Catalog { get; } = [.. GarminDataTypeCatalog.All.Select(t => t.ToDomain())];

    public IReadOnlyList<DataType> DataTypes => Catalog;

    /// <summary>Ein Schlüssel gilt immer für alle Datentypen.</summary>
    public Task<IReadOnlyList<DataType>> GetGrantedTypesAsync(CancellationToken cancellationToken) =>
        Task.FromResult(tokens.HasKey ? DataTypes : []);

    /// <summary>Ein Schlüssel gilt auch für Strecken.</summary>
    public Task<bool> IsGrantedAsync(CancellationToken cancellationToken) => Task.FromResult(tokens.HasKey);

    /// <summary>Garmin liefert die Datei der Uhr als FIT in einem ZIP-Archiv.</summary>
    public async Task<string?> FetchTrackAsync(string exerciseName, CancellationToken cancellationToken)
    {
        var uri = $"{GarminLoginClient.Host}/download-service/files/activity/{Uri.EscapeDataString(exerciseName)}";
        using var response = await _api.SendAsync(
            () => new HttpRequestMessage(HttpMethod.Get, uri), cancellationToken, HttpStatusCode.NotFound);
        var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (!response.IsSuccessStatusCode || content.Length == 0)
        {
            return null;
        }

        try
        {
            return ReadTrack(content) is { } track && track.Points.Any(p => p.Latitude is not null)
                ? TcxDocument.Write(track.Points, track.Sport)
                : null;
        }
        catch (InvalidDataException exception)
        {
            throw new UnreadableTrackException($"Die Datei zu Training {exerciseName} ist nicht lesbar. {exception.Message}", exception);
        }
    }

    /// <returns>null bei Trainings, die jemand als GPX oder TCX hochgeladen hat.</returns>
    private static FitTrack? ReadTrack(byte[] zip)
    {
        using var archive = new ZipArchive(new MemoryStream(zip));
        if (archive.Entries.FirstOrDefault(e => e.Name.EndsWith(".fit", StringComparison.OrdinalIgnoreCase)) is not { } entry)
        {
            return null;
        }

        if (entry.Length > MaxTrackBytes)
        {
            throw new InvalidDataException("Die Datei ist zu groß.");
        }

        // ReadExactly liest höchstens die angekündigte Länge.
        var file = new byte[entry.Length];
        using var stream = entry.Open();
        try
        {
            stream.ReadExactly(file);
        }
        catch (EndOfStreamException exception)
        {
            throw new InvalidDataException("Das ZIP-Archiv ist beschädigt.", exception);
        }

        return FitFile.Read(file);
    }

    public async Task<IReadOnlyList<DataPoint>> FetchAsync(DataType type, DayRange range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        var garminType = TypesById[type.Id];
        var start = range.Start > garminType.Since ? range.Start : garminType.Since;
        var last = range.End;
        var points = new List<DataPoint>();
        if (garminType.IsOptional && start.AddDays(2) < last)
        {
            await FetchRangeAsync(garminType, start, start, points, cancellationToken);
            await FetchRangeAsync(garminType, last.AddDays(-1), last.AddDays(-1), points, cancellationToken);
            if (points.Count == 0)
            {
                return [];
            }

            start = start.AddDays(1);
            last = last.AddDays(-1);
        }

        while (start < last)
        {
            var end = garminType.OneDayPerRequest ? start.AddDays(1) : last;
            await FetchRangeAsync(garminType, start, end.AddDays(-1), points, cancellationToken);
            start = end;
        }

        return [.. points.Where(p => range.Contains(p.Day))];
    }

    public bool CanInspect(DataType type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return GarminFields.Documented.ContainsKey(type.Id);
    }

    public async Task<IReadOnlyList<ResponseField>?> FindUndocumentedFieldsAsync(DataType type, DateOnly day, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(type);
        var garminType = TypesById[type.Id];
        var path = garminType.Path(Iso(day), Iso(day));
        using var json = await GetAsync(garminType.PageSize == 0 ? path : $"{path}&start=0&limit=5", HttpStatusCode.NotFound, cancellationToken);
        if (json is null || garminType.DetailPath is null)
        {
            return json is null ? null : GarminFields.FindUndocumented(type.Id, json.RootElement);
        }

        if (GarminParser.List(json.RootElement, "").Select(GarminParser.ActivityId).OfType<string>().FirstOrDefault() is not { } id)
        {
            return null;
        }

        using var detail = await GetAsync(garminType.DetailPath(id), HttpStatusCode.NotFound, cancellationToken);
        return detail is null ? null : GarminFields.FindUndocumented(type.Id, detail.RootElement);
    }

    private async Task FetchRangeAsync(
        GarminDataType type, DateOnly first, DateOnly last, List<DataPoint> points, CancellationToken cancellationToken)
    {
        var path = type.Path(Iso(first), Iso(last));
        for (var page = 0; page < MaxPages; page++)
        {
            var uri = type.PageSize == 0 ? path : $"{path}&start={page * type.PageSize}&limit={type.PageSize}";
            using var json = await GetAsync(uri, type.IsOptional ? HttpStatusCode.NotFound : null, cancellationToken);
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
