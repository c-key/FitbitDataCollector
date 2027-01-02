using System.Buffers.Binary;
using System.Text;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Garmin;

/// <param name="Sport">Schreibweise wie in TCX.</param>
internal sealed record FitTrack(IReadOnlyList<TrackPoint> Points, string Sport);

/// <summary>Liest Strecke, Höhe und Puls aus einer FIT-Datei. Alle anderen Nachrichten überspringt der Leser.</summary>
/// <remarks>
/// https://developer.garmin.com/fit/protocol/. Eine Definition beschreibt Länge und Felder der Nachrichten,
/// die danach unter derselben Nummer (0 bis 15) folgen.
/// </remarks>
internal static class FitFile
{
    private const int SessionMessage = 18;
    private const int RecordMessage = 20;
    private const int SportField = 5;
    private const int TimestampField = 253;
    private const double DegreesPerSemicircle = 180 / 2147483648.0;
    private static readonly DateTimeOffset Epoch = new(1989, 12, 31, 0, 0, 0, TimeSpan.Zero);

    private sealed record Field(int Number, int Size);

    private sealed record Definition(int Message, bool BigEndian, IReadOnlyList<Field> Fields, int DeveloperBytes);

    /// <exception cref="InvalidDataException">Die Datei ist keine FIT-Datei oder abgeschnitten.</exception>
    public static FitTrack Read(ReadOnlySpan<byte> file)
    {
        if (file.Length < 12 || file[0] < 12 || !file.Slice(8, 4).SequenceEqual(".FIT"u8))
        {
            throw new InvalidDataException("Keine FIT-Datei.");
        }

        long end = file[0] + (long)BinaryPrimitives.ReadUInt32LittleEndian(file[4..]);
        if (end > file.Length)
        {
            throw new InvalidDataException("Die FIT-Datei ist abgeschnitten.");
        }

        var data = file[file[0]..(int)end];
        var definitions = new Definition?[16];
        var points = new List<TrackPoint>();
        var sport = "Other";
        uint timestamp = 0;
        try
        {
            while (!data.IsEmpty)
            {
                var header = data[0];
                data = data[1..];
                var isCompressed = (header & 0x80) != 0;
                if (!isCompressed && (header & 0x40) != 0)
                {
                    definitions[header & 0x0F] = ReadDefinition(ref data, hasDeveloperFields: (header & 0x20) != 0);
                    continue;
                }

                var definition = definitions[isCompressed ? (header >> 5) & 0x03 : header & 0x0F]
                    ?? throw new InvalidDataException("Die FIT-Datei enthält Daten ohne Definition.");
                if (isCompressed)
                {
                    // Der Kopf nennt nur die unteren fünf Bit der Zeit. Ein kleinerer Wert als zuletzt heißt: einmal übergelaufen.
                    timestamp += ((header & 0x1Fu) - timestamp) & 0x1F;
                }

                var values = ReadValues(ref data, definition);
                timestamp = values.TryGetValue(TimestampField, out var time) ? (uint)time : timestamp;
                if (definition.Message == RecordMessage)
                {
                    points.Add(CreatePoint(values, timestamp));
                }
                else if (definition.Message == SessionMessage && values.TryGetValue(SportField, out var number))
                {
                    sport = number switch { 1 => "Running", 2 => "Biking", _ => "Other" };
                }
            }
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidDataException("Die FIT-Datei ist beschädigt.", exception);
        }

        return new FitTrack(points, sport);
    }

    private static Definition ReadDefinition(ref ReadOnlySpan<byte> data, bool hasDeveloperFields)
    {
        var bigEndian = data[..5][1] == 1;
        var message = bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data[2..]) : BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        var count = data[4];
        data = data[5..];
        var fields = new List<Field>(count);
        for (var i = 0; i < count; i++)
        {
            fields.Add(new Field(data[..3][0], data[1]));
            data = data[3..];
        }

        var developerBytes = 0;
        if (hasDeveloperFields)
        {
            var developerCount = data[..1][0];
            data = data[1..];
            for (var i = 0; i < developerCount; i++)
            {
                developerBytes += data[..3][1];
                data = data[3..];
            }
        }

        return new Definition(message, bigEndian, fields, developerBytes);
    }

    /// <summary>Gibt nur die Felder zurück, die der Collector braucht und für die die Uhr einen Wert hat.</summary>
    private static Dictionary<int, long> ReadValues(ref ReadOnlySpan<byte> data, Definition definition)
    {
        var values = new Dictionary<int, long>();
        foreach (var field in definition.Fields)
        {
            var bytes = data[..field.Size];
            data = data[field.Size..];
            if (ReadValue(definition, field, bytes) is { } value)
            {
                values[field.Number] = value;
            }
        }

        data = data[definition.DeveloperBytes..];
        return values;
    }

    /// <summary>Der größte Wert eines Typs bedeutet „nicht gemessen“.</summary>
    private static long? ReadValue(Definition definition, Field field, ReadOnlySpan<byte> bytes)
    {
        switch (definition.Message, field.Number, field.Size)
        {
            case (_, TimestampField, 4):
            case (RecordMessage, 5 or 78, 4):
                var number = definition.BigEndian ? BinaryPrimitives.ReadUInt32BigEndian(bytes) : BinaryPrimitives.ReadUInt32LittleEndian(bytes);
                return number == uint.MaxValue ? null : number;
            case (RecordMessage, 0 or 1, 4):
                var position = definition.BigEndian ? BinaryPrimitives.ReadInt32BigEndian(bytes) : BinaryPrimitives.ReadInt32LittleEndian(bytes);
                return position == int.MaxValue ? null : position;
            case (RecordMessage, 2, 2):
                var altitude = definition.BigEndian ? BinaryPrimitives.ReadUInt16BigEndian(bytes) : BinaryPrimitives.ReadUInt16LittleEndian(bytes);
                return altitude == ushort.MaxValue ? null : altitude;
            case (RecordMessage, 3, 1):
            case (SessionMessage, SportField, 1):
                return bytes[0] == byte.MaxValue ? null : bytes[0];
            default:
                return null;
        }
    }

    private static TrackPoint CreatePoint(Dictionary<int, long> values, uint timestamp)
    {
        return new TrackPoint(
            Epoch.AddSeconds(timestamp),
            Value(0) * DegreesPerSemicircle,
            Value(1) * DegreesPerSemicircle,
            ((Value(78) ?? Value(2)) / 5) - 500,
            Value(3),
            Value(5) / 100);

        double? Value(int field) => values.TryGetValue(field, out var value) ? value : null;
    }
}
