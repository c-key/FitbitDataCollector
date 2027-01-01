using System.IO.Compression;
using System.Text;
using HealthDataCollector.Core.Ports;
using ICSharpCode.SharpZipLib;
using ICSharpCode.SharpZipLib.Zip;
using ZipFile = ICSharpCode.SharpZipLib.Zip.ZipFile;

namespace HealthDataCollector.Import;

/// <summary>Packt eine Exportdatei aus GZIP oder ZIP aus.</summary>
internal static class FileContent
{
    /// <summary>Jahre an Einträgen von Hand sind wenige Megabyte. Die Grenze schützt vor absichtlich überlangen Archiven.</summary>
    internal const int MaxBytes = 100 * 1024 * 1024;

    public static HealthFileContent Read(Stream file, string? password, IReadOnlyList<IHealthFileFormat> formats)
    {
        file.Position = 0;
        Span<byte> start = stackalloc byte[2];
        var length = file.ReadAtLeast(start, start.Length, throwOnEndOfStream: false);
        file.Position = 0;
        if (length < start.Length)
        {
            throw new ImportException("Die Datei ist leer.");
        }

        try
        {
            return start switch
            {
                [0x1F, 0x8B] => Plain(new GZipStream(file, CompressionMode.Decompress)),
                [(byte)'P', (byte)'K'] => Unzip(file, password, formats),
                _ => Plain(file),
            };
        }
        catch (Exception exception) when (exception is InvalidDataException or SharpZipBaseException)
        {
            throw new ImportException("Die Datei ist beschädigt oder unvollständig.", exception);
        }
    }

    private static HealthFileContent Plain(Stream stream) => new(ReadText(stream), new Dictionary<string, string>());

    private static HealthFileContent Unzip(Stream file, string? password, IReadOnlyList<IHealthFileFormat> formats)
    {
        var mains = formats.Select(f => f.ArchiveEntry).OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var wanted = mains.Concat(formats.SelectMany(f => f.ArchiveExtras)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        using var zip = new ZipFile(file, leaveOpen: true) { Password = password };
        var texts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Nur die Messwerte und ihre Beschreibung. Fotos und Tagebuch-Anhänge bleiben ungelesen.
        foreach (var entry in zip.Cast<ZipEntry>().Where(e => e.IsFile))
        {
            var name = Path.GetFileName(entry.Name);
            if (wanted.Contains(name))
            {
                texts[name] = ReadEntry(zip, entry, password);
            }
        }

        var main = texts.Keys.FirstOrDefault(mains.Contains)
            ?? throw new ImportException("Das ZIP enthält keine bekannte Datei mit Messwerten. In openScale ist der CSV-Export richtig, nicht die Sicherung der Datenbank. Bei anderen Apps packe das ZIP aus und wähle die Datei darin.");
        return new HealthFileContent(texts[main], texts);
    }

    private static string ReadEntry(ZipFile zip, ZipEntry entry, string? password)
    {
        if (entry.IsCrypted && string.IsNullOrEmpty(password))
        {
            throw new ImportException("Die Datei ist verschlüsselt. Bitte das Passwort eingeben.");
        }

        try
        {
            using var stream = zip.GetInputStream(entry);
            return ReadText(stream);
        }
        catch (SharpZipBaseException exception) when (entry.IsCrypted)
        {
            throw new ImportException("Das Passwort passt nicht zu dieser Datei.", exception);
        }
    }

    private static string ReadText(Stream stream)
    {
        using var content = new MemoryStream();
        var buffer = new byte[81_920];
        int read;
        while ((read = stream.Read(buffer)) > 0)
        {
            if (content.Length + read > MaxBytes)
            {
                throw new ImportException("Die Datei ist ausgepackt größer als 100 MB.");
            }

            content.Write(buffer, 0, read);
        }

        content.Position = 0;
        using var reader = new StreamReader(content, Encoding.UTF8);
        return reader.ReadToEnd().TrimStart();
    }
}
