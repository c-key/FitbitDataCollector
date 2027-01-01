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
    public static double? Positive(string text) => Number(text) is { } value and > 0 ? value : null;

    public static double? Number(string text) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) ? value : null;

    public static DateTime? Time(string text) =>
        DateTime.TryParseExact(text.Trim().Replace('T', ' '), TimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    /// <summary>Liest den Tag aus einem Datum mit oder ohne Uhrzeit.</summary>
    public static DateOnly? Day(string text) =>
        text.Length >= 10 && DateOnly.TryParseExact(text.AsSpan(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day
            : null;

    public static Note Note(DateTime local, TimeZoneInfo zone, string topic, string text) => new(local, Offset(local, zone), topic, text.Trim());

    public static DataPoint Point(DateTime local, TimeZoneInfo zone, IReadOnlyList<MetricValue> values) =>
        new(local, local, local, Offset(local, zone), null, values, null);

    private static int Offset(DateTime local, TimeZoneInfo zone) => (int)zone.GetUtcOffset(local).TotalMinutes;
}
