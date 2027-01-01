using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Core.Ports;

/// <summary>
/// Das Exportformat einer App. Für eine weitere App genügt eine neue Umsetzung dieser Schnittstelle:
/// Erkennung, Datenbank und Oberfläche richten sich nach ihrem Katalog.
/// </summary>
public interface IHealthFileFormat
{
    /// <summary>Name der App und ihre Messreihen. Gibt es eine Messreihe schon bei einer anderen Quelle, gelten deren Schlüssel, Bezeichnung und Einheit.</summary>
    SourceCatalog Catalog { get; }

    /// <summary>Dateiname der Messwerte in einem ZIP. null, wenn die App kein ZIP schreibt.</summary>
    string? ArchiveEntry { get; }

    /// <summary>Weitere Dateien im ZIP, die das Format braucht. Alle übrigen bleiben ungelesen.</summary>
    IReadOnlyList<string> ArchiveExtras { get; }

    /// <summary>Erkennt die App am Inhalt, denn Dateinamen ändern sich beim Kopieren.</summary>
    bool Matches(HealthFileContent content);

    /// <param name="profile">Die gewählte Person, wenn die Datei mehrere enthält.</param>
    /// <param name="zone">Für Apps, die Ortszeit ohne Zeitzone speichern.</param>
    /// <exception cref="ImportException">Die Datei ist beschädigt.</exception>
    /// <exception cref="ProfileRequiredException">Die Datei enthält mehrere Personen.</exception>
    ImportedFile Read(HealthFileContent content, string? profile, TimeZoneInfo zone);
}

/// <summary>Der ausgepackte Text einer Exportdatei.</summary>
/// <param name="Main">Die Datei mit den Messwerten.</param>
/// <param name="Others">Weitere Dateien aus dem ZIP nach ihrem Namen.</param>
public sealed record HealthFileContent(string Main, IReadOnlyDictionary<string, string> Others);

/// <param name="SkippedRows">Zeilen ohne lesbares Datum.</param>
/// <param name="Notes">Was die Person in der App dazugeschrieben oder angekreuzt hat.</param>
/// <param name="Hints">Was beim Lesen angenommen oder weggelassen wurde.</param>
public sealed record ImportedFile(
    string Source, IReadOnlyList<DataPoint> Points, int SkippedRows, IReadOnlyList<Note> Notes, IReadOnlyList<string> Hints);

/// <summary>Die Meldung ist für die Oberfläche gedacht und enthält keine Messwerte.</summary>
public class ImportException : Exception
{
    public ImportException()
    {
    }

    public ImportException(string message)
        : base(message)
    {
    }

    public ImportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

public sealed record ImportProfile(string Id, string Name);

public sealed class ProfileRequiredException : ImportException
{
    public ProfileRequiredException()
    {
    }

    public ProfileRequiredException(string message)
        : base(message)
    {
    }

    public ProfileRequiredException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public ProfileRequiredException(IReadOnlyList<ImportProfile> profiles)
        : base("Die Datei enthält mehrere Personen. Bitte eine auswählen.") => Profiles = profiles;

    public IReadOnlyList<ImportProfile> Profiles { get; } = [];
}
