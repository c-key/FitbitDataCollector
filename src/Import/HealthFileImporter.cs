using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Import;

/// <summary>Sucht zu einer Exportdatei das passende Format.</summary>
public sealed class HealthFileImporter(IReadOnlyList<IHealthFileFormat> formats)
{
    /// <summary>Alle mitgelieferten Formate. Eine neue App kommt hier dazu.</summary>
    public static IReadOnlyList<IHealthFileFormat> BuiltIn { get; } =
    [
        new OpenScaleFormat(), new MediLogFormat(), new PeriodicalFormat(), new DripFormat(),
        new MensinatorFormat(), new BlueMoonFormat(), new ClueFormat(), new FloFormat(),
    ];

    public IReadOnlyList<SourceCatalog> Catalogs { get; } = [.. formats.Select(f => f.Catalog)];

    private string Names => string.Join(", ", formats.Select(f => f.Catalog.Source));

    /// <param name="file">Muss sich zurückspulen lassen.</param>
    /// <param name="password">Nur für verschlüsselte ZIP-Dateien.</param>
    /// <param name="profile">Die gewählte Person, wenn die Datei mehrere enthält.</param>
    /// <param name="zone">Für Apps, die Ortszeit ohne Zeitzone speichern.</param>
    /// <exception cref="ImportException">Die Datei ist unbekannt, beschädigt oder verschlüsselt.</exception>
    /// <exception cref="ProfileRequiredException">Die Datei enthält mehrere Personen.</exception>
    public ImportedFile Read(Stream file, string? password, string? profile, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(zone);
        var content = FileContent.Read(file, password, formats);
        var format = formats.FirstOrDefault(f => f.Matches(content))
            ?? throw new ImportException($"Dieses Format ist unbekannt. Lesbar sind Exporte aus: {Names}.");
        return format.Read(content, profile, zone);
    }
}
