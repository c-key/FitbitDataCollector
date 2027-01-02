using HealthDataCollector.Core.Domain;
using HealthDataCollector.Garmin;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Die Dateien sind von Hand nach der Protokollbeschreibung zusammengesetzt.</summary>
public class FitFileTests
{
    private const uint Start = 1_000_000_000;
    private static readonly DateTimeOffset Epoch = new(1989, 12, 31, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Zeit, Breite, Länge, Höhe, Puls, Distanz.</summary>
    private static readonly byte[] RecordDefinition =
        [0x40, 0, 0, 20, 0, 6, 253, 4, 0x86, 0, 4, 0x85, 1, 4, 0x85, 2, 2, 0x84, 3, 1, 0x02, 5, 4, 0x86];

    /// <summary>Zwei Punkte, beim zweiten fehlt der Puls.</summary>
    public static byte[] Run() => File(
        RecordDefinition,
        [0, .. Bytes(Start), .. Bytes(Semicircles(45)), .. Bytes(Semicircles(-90)), .. Bytes((ushort)3100), 140, .. Bytes(0u)],
        [0, .. Bytes(Start + 1), .. Bytes(Semicircles(45)), .. Bytes(Semicircles(-90)), .. Bytes((ushort)3105), 0xFF, .. Bytes(350u)],
        [0x41, 0, 0, 18, 0, 1, 5, 1, 0x00],
        [1, 1]);

    [Fact]
    public void Points_are_converted_to_common_units()
    {
        var (points, sport) = FitFile.Read(Run());

        Assert.Equal("Running", sport);
        Assert.Equal(
            [
                new TrackPoint(Epoch.AddSeconds(Start), 45, -90, 120, 140, 0),
                new TrackPoint(Epoch.AddSeconds(Start + 1), 45, -90, 121, null, 3.5),
            ],
            points);
    }

    [Fact]
    public void Missing_values_stay_empty()
    {
        var point = Assert.Single(FitFile.Read(File(
            RecordDefinition,
            [0, .. Bytes(Start), .. Bytes(int.MaxValue), .. Bytes(int.MaxValue), 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF])).Points);

        Assert.Equal(new TrackPoint(Epoch.AddSeconds(Start), null, null, null, null, null), point);
    }

    [Fact]
    public void Big_endian_developer_fields_and_the_fine_altitude_are_understood()
    {
        var point = Assert.Single(FitFile.Read(File(
            [0x60, 0, 1, 0, 20, 2, 253, 4, 0x86, 78, 4, 0x86, 1, 0, 3, 0],
            [0, .. Bytes(Start).Reverse(), .. Bytes(2600u).Reverse(), 7, 7, 7])).Points);

        Assert.Equal((Epoch.AddSeconds(Start), 20), (point.Time, point.Altitude));
    }

    [Fact]
    public void Short_timestamps_count_on_from_the_last_full_one()
    {
        const uint full = (Start & ~0x1Fu) + 30;
        var points = FitFile.Read(File(
            RecordDefinition,
            [0, .. Bytes(full), .. Bytes(0), .. Bytes(0), 0, 0, 100, .. Bytes(0u)],
            [0x41, 0, 0, 20, 0, 1, 3, 1, 0x02],
            [0x80 | 0x20 | 31, 101],
            [0x80 | 0x20 | 2, 102])).Points;

        Assert.Equal([0, 1, 4], points.Select(p => (p.Time - points[0].Time).TotalSeconds));
        Assert.Equal([100, 101, 102], points.Select(p => p.HeartRate));
    }

    [Fact]
    public void Broken_files_are_refused()
    {
        var run = Run();

        Assert.Throws<InvalidDataException>(() => FitFile.Read([]));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(new byte[40]));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(run.AsSpan(..^10)));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(File([0, 1, 2])));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(File(RecordDefinition, [0, 1, 2])));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(File([0x40, 0, 0])));
        Assert.Throws<InvalidDataException>(() => FitFile.Read(File([0x40, 0, 0, 20, 0, 3, 253])));
    }

    private static byte[] File(params byte[][] messages)
    {
        byte[] data = [.. messages.SelectMany(m => m)];
        return [14, 0x20, 0, 0, .. Bytes((uint)data.Length), .. ".FIT"u8, 0, 0, .. data, 0, 0];
    }

    private static int Semicircles(double degrees) => (int)(degrees / 180 * 2147483648.0);

    private static byte[] Bytes(uint value) => BitConverter.GetBytes(value);

    private static byte[] Bytes(int value) => BitConverter.GetBytes(value);

    private static byte[] Bytes(ushort value) => BitConverter.GetBytes(value);
}
