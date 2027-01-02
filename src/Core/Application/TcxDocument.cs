using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Application;

/// <summary>Strecken liegen als TCX in der Datenbank, weil Google sie so liefert und andere Programme das Format lesen.</summary>
public static class TcxDocument
{
    private static readonly XNamespace Namespace = "http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2";

    /// <exception cref="XmlException">Das Dokument ist kein gültiges XML.</exception>
    public static IReadOnlyList<TrackPoint> Read(string tcx)
    {
        // XDocument.Parse würde eine DTD auswerten, der XmlReader lehnt sie ab.
        using var text = new StringReader(tcx);
        using var reader = XmlReader.Create(text);
        return
        [
            .. from point in XDocument.Load(reader).Descendants(Namespace + "Trackpoint")
               let time = point.Element(Namespace + "Time")?.Value
               where DateTimeOffset.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out _)
               let position = point.Element(Namespace + "Position")
               select new TrackPoint(
                   DateTimeOffset.Parse(time, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal),
                   Number(position, "LatitudeDegrees"),
                   Number(position, "LongitudeDegrees"),
                   Number(point, "AltitudeMeters"),
                   Number(point.Element(Namespace + "HeartRateBpm"), "Value"),
                   Number(point, "DistanceMeters")),
        ];
    }

    /// <param name="sport">TCX kennt nur Running, Biking und Other.</param>
    public static string Write(IReadOnlyList<TrackPoint> track, string sport)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentOutOfRangeException.ThrowIfZero(track.Count, nameof(track));
        var start = track[0].Time.UtcDateTime;
        return new XDocument(
            new XElement(Namespace + "TrainingCenterDatabase",
                new XElement(Namespace + "Activities",
                    new XElement(Namespace + "Activity",
                        new XAttribute("Sport", sport),
                        new XElement(Namespace + "Id", start),
                        new XElement(Namespace + "Lap",
                            new XAttribute("StartTime", start),
                            new XElement(Namespace + "TotalTimeSeconds", (track[^1].Time - track[0].Time).TotalSeconds),
                            new XElement(Namespace + "DistanceMeters", track.Max(p => p.Meters) ?? 0),
                            // Pflichtfeld im Format. Die Kalorien stehen beim Training.
                            new XElement(Namespace + "Calories", 0),
                            new XElement(Namespace + "Intensity", "Active"),
                            new XElement(Namespace + "TriggerMethod", "Manual"),
                            new XElement(Namespace + "Track", track.Select(WritePoint))))))).ToString(SaveOptions.DisableFormatting);
    }

    private static XElement WritePoint(TrackPoint point) => new(
        Namespace + "Trackpoint",
        new XElement(Namespace + "Time", point.Time.UtcDateTime),
        point is { Latitude: { } latitude, Longitude: { } longitude }
            ? new XElement(Namespace + "Position",
                new XElement(Namespace + "LatitudeDegrees", latitude),
                new XElement(Namespace + "LongitudeDegrees", longitude))
            : null,
        point.Altitude is { } altitude ? new XElement(Namespace + "AltitudeMeters", altitude) : null,
        point.Meters is { } meters ? new XElement(Namespace + "DistanceMeters", meters) : null,
        point.HeartRate is { } heartRate
            ? new XElement(Namespace + "HeartRateBpm", new XElement(Namespace + "Value", heartRate))
            : null);

    private static double? Number(XElement? parent, string name) =>
        double.TryParse(parent?.Element(Namespace + name)?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
        && double.IsFinite(value)
            ? value
            : null;
}
