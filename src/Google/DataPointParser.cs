using System.Text.Json;
using FitbitDataCollector.Core.Domain;
using static FitbitDataCollector.Google.JsonValues;

namespace FitbitDataCollector.Google;

internal static class DataPointParser
{
    /// <returns>null, wenn dem Punkt Zeitstempel oder Nutzdaten fehlen.</returns>
    public static DataPoint? Parse(GoogleDataType type, JsonElement point)
    {
        if (Find(point, type.JsonProperty) is not { ValueKind: JsonValueKind.Object } payload)
        {
            return null;
        }

        var times = type switch
        {
            { Mode: FetchMode.DailyRollUp } => FullDay(point, "civilStartTime.date"),
            { Kind: PointKind.Daily } => FullDay(payload, "date"),
            { Kind: PointKind.Sample } => LocalTimestamp(payload, "sampleTime.physicalTime", "sampleTime.utcOffset") is { } sample
                ? (sample, sample)
                : null,
            _ => Between(payload),
        };

        if (times is not var (start, end))
        {
            return null;
        }

        var anchor = type.Kind == PointKind.Sleep ? end : start;
        var values = new List<MetricValue>(type.Metrics.Count);
        foreach (var metric in type.Metrics)
        {
            if (metric.Value(payload) is { } value)
            {
                values.Add(new MetricValue(metric.Metric.Key, value));
            }
        }

        return new DataPoint(
            anchor.DateTime,
            start.DateTime,
            end.DateTime,
            (int)anchor.Offset.TotalMinutes,
            Text(point, "dataPointName") ?? Text(point, "name"),
            values,
            type.KeepJson ? point.GetRawText() : null,
            Find(payload, "exerciseMetadata.hasGps") is { ValueKind: JsonValueKind.True });
    }

    private static (DateTimeOffset Start, DateTimeOffset End)? Between(JsonElement payload)
    {
        if (LocalTimestamp(payload, "interval.startTime", "interval.startUtcOffset") is not { } start)
        {
            return null;
        }

        return (start, LocalTimestamp(payload, "interval.endTime", "interval.endUtcOffset") ?? start);
    }

    private static (DateTimeOffset Start, DateTimeOffset End)? FullDay(JsonElement element, string path)
    {
        if (Find(element, path) is not { } date
            || Number(date, "year") is not { } year
            || Number(date, "month") is not { } month
            || Number(date, "day") is not { } day)
        {
            return null;
        }

        var start = new DateTimeOffset((int)year, (int)month, (int)day, 0, 0, 0, TimeSpan.Zero);
        return (start, start.AddDays(1));
    }
}
