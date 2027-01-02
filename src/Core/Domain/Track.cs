namespace HealthDataCollector.Core.Domain;

/// <summary>Ein Punkt einer aufgezeichneten Strecke. Die Uhr lässt Werte aus, z. B. die Position im Tunnel.</summary>
/// <param name="Meters">Zurückgelegter Weg seit dem Beginn.</param>
public sealed record TrackPoint(
    DateTimeOffset Time, double? Latitude, double? Longitude, double? Altitude, double? HeartRate, double? Meters);

/// <param name="Minutes">Zeit seit dem Beginn.</param>
/// <param name="X">Meter östlich des Startpunkts.</param>
/// <param name="Y">Meter nördlich des Startpunkts.</param>
public sealed record TrackShapePoint(double Minutes, double Meters, double? X, double? Y, double? Altitude, double? HeartRate);

/// <summary>Form einer Strecke ohne Koordinaten, damit sie sich ohne Karte zeichnen lässt.</summary>
public static class TrackShape
{
    private const double MetersPerDegree = 111_320;

    /// <param name="maxPoints">Mehr Punkte sieht man auf dem Bildschirm nicht.</param>
    public static IReadOnlyList<TrackShapePoint> Create(IReadOnlyList<TrackPoint> track, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxPoints, 2);
        if (track.Count == 0)
        {
            return [];
        }

        var start = track.FirstOrDefault(p => p.Latitude is not null && p.Longitude is not null);
        var knowsDistance = track.Any(p => p.Meters is not null);
        var meters = 0.0;
        (double X, double Y)? previous = null;
        var points = new List<TrackShapePoint>(track.Count);
        foreach (var point in track)
        {
            (double X, double Y)? position = null;
            if (start is { Latitude: { } startLatitude, Longitude: { } startLongitude }
                && point is { Latitude: { } latitude, Longitude: { } longitude })
            {
                // Auf wenigen Kilometern ist die Erde flach genug. Der Rest hält die Strecke über den 180. Längengrad zusammen.
                var x = Math.IEEERemainder(longitude - startLongitude, 360) * MetersPerDegree * Math.Cos(startLatitude * Math.PI / 180);
                position = (x, (latitude - startLatitude) * MetersPerDegree);
            }

            if (knowsDistance)
            {
                meters = Math.Max(meters, point.Meters ?? 0);
            }
            else if (position is { } to)
            {
                meters += previous is { } from ? Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2)) : 0;
                previous = to;
            }

            points.Add(new TrackShapePoint(
                Math.Round((point.Time - track[0].Time).TotalMinutes, 2),
                Math.Round(meters, 1),
                Round(position?.X),
                Round(position?.Y),
                Round(point.Altitude),
                point.HeartRate));
        }

        var step = (int)Math.Ceiling((points.Count - 1) / (maxPoints - 1.0));
        return step <= 1 ? points : [.. points.Where((_, i) => i % step == 0 || i == points.Count - 1)];
    }

    private static double? Round(double? value) => value is { } known ? Math.Round(known, 1) : null;
}
