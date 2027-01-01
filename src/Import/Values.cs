using System.Globalization;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Import;

internal static class Values
{
    private static readonly string[] TimeFormats =
    [
        "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy-MM-dd",
    ];

    /// <returns>null bei leeren, unlesbaren und nicht positiven Angaben. Eine Waage schreibt 0, wenn sie nichts gemessen hat.</returns>
    public static double? Positive(string text) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && value > 0 && double.IsFinite(value)
            ? value
            : null;

    public static DateTime? Time(string text) =>
        DateTime.TryParseExact(text.Trim().Replace('T', ' '), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    public static DataPoint Point(DateTime local, TimeZoneInfo zone, IReadOnlyList<MetricValue> values) =>
        new(local, local, local, (int)zone.GetUtcOffset(local).TotalMinutes, null, values, null);
}
