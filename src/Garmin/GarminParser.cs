using System.Globalization;
using System.Text.Json;
using HealthDataCollector.Core.Domain;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

/// <summary>Zerlegt Antworten der Garmin Personal API in Datenpunkte.</summary>
internal static class GarminParser
{
    /// <summary>Ein Eintrag je Kalendertag.</summary>
    public static IEnumerable<DataPoint> Days(
        GarminDataType type, IEnumerable<JsonElement> entries, Func<JsonElement, DateOnly?> readDay, bool keepJson)
    {
        foreach (var entry in entries)
        {
            if (readDay(entry) is { } day && type.ReadValues(entry) is { Count: > 0 } values)
            {
                var start = day.ToDateTime(TimeOnly.MinValue);
                yield return new DataPoint(start, start, start.AddDays(1), 0, null, values, keepJson ? entry.GetRawText() : null);
            }
        }
    }

    /// <summary>Werteverlauf eines Tages als Tabelle. Welche Spalte was enthält, sagt eine Beschreibung daneben.</summary>
    /// <param name="minimum">Kleinster gültiger Wert, darunter stehen Platzhalter für „nicht gemessen“.</param>
    public static IEnumerable<DataPoint> Curve(
        GarminDataType type, JsonElement day, TimeZoneInfo zone, string rowsPath, string columnsPath, string valueColumn, double minimum)
    {
        if (FindColumn(day, columnsPath, "timestamp") is not { } timeIndex || FindColumn(day, columnsPath, valueColumn) is not { } valueIndex)
        {
            yield break;
        }

        var startOffset = GarminTime.Local(day, "startTimestampGMT", "startTimestampLocal", zone)?.Offset;
        var endOffset = GarminTime.Local(day, "endTimestampGMT", "endTimestampLocal", zone)?.Offset;
        var seen = new HashSet<DateTimeOffset>();
        foreach (var row in List(day, rowsPath))
        {
            if (Cell(row, timeIndex) is not { } timeCell
                || GarminTime.Milliseconds(timeCell) is not { } utc
                || Cell(row, valueIndex) is not { ValueKind: JsonValueKind.Number } cell
                || cell.GetDouble() is var value && value < minimum
                || !seen.Add(utc))
            {
                continue;
            }

            // Am Tag der Zeitumstellung gelten zwei Versätze. Welcher wann gilt, weiß nur die Zeitzone des Rechners.
            var fromZone = zone.GetUtcOffset(utc);
            var offset = startOffset is null || fromZone == endOffset ? fromZone : startOffset.Value;
            yield return Sample(utc.ToOffset(offset), [new MetricValue(type.Metrics[0].Metric.Key, value)]);
        }
    }

    /// <summary>Liste einzelner Messungen mit Zeit in GMT und Ortszeit.</summary>
    public static IEnumerable<DataPoint> Samples(
        GarminDataType type, IEnumerable<JsonElement> entries, TimeZoneInfo zone, string gmtPath, string localPath, bool keepJson) =>
        from entry in entries
        let time = GarminTime.Local(entry, gmtPath, localPath, zone)
        where time is not null
        let values = type.ReadValues(entry)
        where values.Count > 0
        select Sample(time.Value, values, keepJson ? entry.GetRawText() : null);

    public static IEnumerable<DataPoint> Sleep(GarminDataType type, JsonElement root, TimeZoneInfo zone)
    {
        foreach (var night in List(root, ""))
        {
            var day = GarminTime.Day(night, "calendarDate");
            if (GarminTime.Local(night, "sleepStartTimestampGMT", "sleepStartTimestampLocal", zone) is { } start
                && GarminTime.Local(night, "sleepEndTimestampGMT", "sleepEndTimestampLocal", zone) is { } end)
            {
                yield return Session(start, end, Anchor(end, day), null, type.ReadValues(night), night);
            }

            foreach (var nap in List(night, "dailyNapDTOS"))
            {
                if (NapTime(nap, "napStartTimestampGMT", "napStartTimeOffset", zone) is { } napStart
                    && NapTime(nap, "napEndTimestampGMT", "napEndTimeOffset", zone) is { } napEnd
                    && Number(nap, "napTimeSec") is { } seconds)
                {
                    yield return Session(napStart, napEnd, Anchor(napEnd, day), null, [new MetricValue("sleep_asleep", seconds / 60)], nap);
                }
            }
        }
    }

    public static IEnumerable<DataPoint> Activities(GarminDataType type, JsonElement root, TimeZoneInfo zone)
    {
        foreach (var activity in List(root, ""))
        {
            if (GarminTime.Local(activity, "startTimeGMT", "startTimeLocal", zone) is { } start
                && ActivityId(activity) is { } id)
            {
                var end = start.AddSeconds(Number(activity, "elapsedDuration") ?? Number(activity, "duration") ?? 0);
                yield return Session(start, end, start, id, type.ReadValues(activity), activity) with
                {
                    HasTrack = Find(activity, "hasPolyline") is { ValueKind: JsonValueKind.True },
                };
            }
        }
    }

    public static string? ActivityId(JsonElement activity) =>
        Number(activity, "activityId")?.ToString("F0", CultureInfo.InvariantCulture);

    public static IEnumerable<JsonElement> List(JsonElement element, string path) =>
        (path.Length == 0 ? element : Find(element, path)) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray() : [];

    /// <summary>
    /// Ein Schlaf zählt zum Tag seines Endes. Nennt Garmin einen anderen Tag, gilt dieser, denn nach ihm wird gefragt.
    /// Sonst fiele der Schlaf am Rand eines Zeitraums aus beiden Abrufen heraus.
    /// </summary>
    private static DateTimeOffset Anchor(DateTimeOffset end, DateOnly? day) =>
        day is null || day == DateOnly.FromDateTime(end.DateTime)
            ? end
            : new DateTimeOffset(day.Value.ToDateTime(TimeOnly.MinValue), end.Offset);

    private static DateTimeOffset? NapTime(JsonElement nap, string gmtPath, string offsetPath, TimeZoneInfo zone)
    {
        var time = GarminTime.Local(nap, gmtPath, gmtPath, zone);
        return Number(nap, offsetPath) is { } minutes and >= -840 and <= 840 ? time?.ToOffset(TimeSpan.FromMinutes(Math.Round(minutes))) : time;
    }

    /// <summary>Die Felder der Beschreibung heißen je Antwort anders, enden aber immer auf „Key“ und „Index“.</summary>
    private static int? FindColumn(JsonElement day, string columnsPath, string name)
    {
        foreach (var column in List(day, columnsPath).Where(c => c.ValueKind == JsonValueKind.Object))
        {
            var fields = column.EnumerateObject().ToList();
            var key = fields.FirstOrDefault(f => f.Name.EndsWith("key", StringComparison.OrdinalIgnoreCase)).Value;
            var index = fields.FirstOrDefault(f => f.Name.EndsWith("index", StringComparison.OrdinalIgnoreCase)).Value;
            if (key.ValueKind == JsonValueKind.String
                && string.Equals(key.GetString(), name, StringComparison.OrdinalIgnoreCase)
                && index.ValueKind == JsonValueKind.Number)
            {
                return index.GetInt32();
            }
        }

        return null;
    }

    private static JsonElement? Cell(JsonElement row, int index) =>
        row.ValueKind == JsonValueKind.Array && index >= 0 && index < row.GetArrayLength() ? row[index] : null;

    private static DataPoint Sample(DateTimeOffset time, IReadOnlyList<MetricValue> values, string? json = null) =>
        new(time.DateTime, time.DateTime, time.DateTime, (int)time.Offset.TotalMinutes, null, values, json);

    private static DataPoint Session(
        DateTimeOffset start, DateTimeOffset end, DateTimeOffset anchor, string? name, IReadOnlyList<MetricValue> values, JsonElement json) =>
        new(anchor.DateTime, start.DateTime, end.DateTime, (int)anchor.Offset.TotalMinutes, name, values, json.GetRawText());
}
