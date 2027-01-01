using System.Text.Json;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Google;

/// <summary>Abrufmethode der Google Health API.</summary>
internal enum FetchMode
{
    /// <summary>Führt mehrere Quellen (Uhr, Handy) zusammen, damit nichts doppelt zählt.</summary>
    Reconcile,
    List,
    DailyRollUp,
}

/// <summary>Bestimmt, wo der Zeitstempel steht und wie der Zeitraum gefiltert wird.</summary>
internal enum PointKind
{
    Sample,
    Interval,
    Daily,

    /// <summary>Zählt zu dem Tag, an dem der Schlaf endet.</summary>
    Sleep,

    /// <summary>Die API filtert hier nur nach „ab Zeitpunkt“ in UTC.</summary>
    Electrocardiogram,
}

/// <param name="Value">Liest den Messwert aus dem typspezifischen JSON-Objekt.</param>
internal sealed record GoogleMetric(Metric Metric, Func<JsonElement, double?> Value);

/// <summary>Übersetzt einen Datentyp des Kerns in die Google Health API.</summary>
internal sealed record GoogleDataType(
    string Id,
    string JsonProperty,
    string Group,
    string Scope,
    PointKind Kind,
    IReadOnlyList<GoogleMetric> Metrics)
{
    public FetchMode Mode { get; init; } = FetchMode.Reconcile;

    public string ApiVersion { get; init; } = "v4";

    public int ChunkDays { get; init; } = 30;

    public int PageSize { get; init; } = 10_000;

    /// <summary>
    /// Hebt zusätzlich das Original-JSON auf. Aus bei Typen mit Werten im Sekunden- oder Minutentakt,
    /// dort steht in <see cref="Metrics"/> schon alles Verwertbare.
    /// </summary>
    public bool KeepJson { get; init; } = true;

    public string FilterPrefix => Id.Replace('-', '_');

    public DataType ToDomain() => new(Id, Group, ChunkDays, [.. Metrics.Select(m => m.Metric)], ApiVersion != "v4");
}
