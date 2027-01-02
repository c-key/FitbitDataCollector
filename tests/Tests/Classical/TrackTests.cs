using System.Xml;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Tests.Classical;

public class TrackTests
{
    private static readonly DateTimeOffset Start = new(2026, 7, 15, 16, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Document_keeps_every_value()
    {
        TrackPoint[] track =
        [
            new(Start, 48.5, -11.25, 512.4, 131, 0),
            new(Start.AddSeconds(1), null, null, null, null, 2.5),
        ];

        Assert.Equal(track, TcxDocument.Read(TcxDocument.Write(track, "Running")));
    }

    [Fact]
    public void Points_without_a_time_and_unknown_numbers_are_skipped()
    {
        var point = Assert.Single(TcxDocument.Read("""
            <TrainingCenterDatabase xmlns="http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2"><Track>
              <Trackpoint><AltitudeMeters>1</AltitudeMeters></Trackpoint>
              <Trackpoint><Time>2026-07-15T18:00:00+02:00</Time><AltitudeMeters>NaN</AltitudeMeters><DistanceMeters>x</DistanceMeters></Trackpoint>
            </Track></TrainingCenterDatabase>
            """));

        Assert.Equal(new TrackPoint(Start, null, null, null, null, null), point);
    }

    [Fact]
    public void Document_with_a_dtd_is_refused() =>
        Assert.Throws<XmlException>(() => TcxDocument.Read("<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>"));

    [Fact]
    public void Shape_is_measured_from_the_start_in_meters()
    {
        var shape = TrackShape.Create(
            [Point(0, null, null), Point(60, 60, 179.999), Point(120, 60, -179.999), Point(180, 60.001, -179.999)], 100);

        Assert.Equal([0, 1, 2, 3], shape.Select(p => p.Minutes));
        Assert.Equal([null, 0, 111.3, 111.3], shape.Select(p => p.X));
        Assert.Equal([null, 0, 0, 111.3], shape.Select(p => p.Y));
        Assert.Equal([0, 0, 111.3, 222.6], shape.Select(p => p.Meters));
    }

    [Fact]
    public void Distance_of_the_watch_wins_and_never_goes_back()
    {
        var shape = TrackShape.Create(
            [Point(0, 0, 0) with { Meters = 5 }, Point(1, 1, 1), Point(2, 2, 2) with { Meters = 4 }, Point(3, 3, 3) with { Meters = 9 }], 100);

        Assert.Equal([5, 5, 5, 9], shape.Select(p => p.Meters));
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    [InlineData(10, 10)]
    [InlineData(11, 6)]
    [InlineData(1000, 10)]
    public void Long_tracks_are_thinned_and_keep_both_ends(int count, int expected)
    {
        var shape = TrackShape.Create([.. Enumerable.Range(0, count).Select(i => Point(60 * i, 0, 0))], 10);

        Assert.Equal(expected, shape.Count);
        Assert.Equal(Math.Max(count - 1, 0), shape.Count == 0 ? 0 : shape[^1].Minutes);
    }

    private static TrackPoint Point(int seconds, double? latitude, double? longitude) =>
        new(Start.AddSeconds(seconds), latitude, longitude, null, null, null);
}
