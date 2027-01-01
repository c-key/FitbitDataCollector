namespace HealthDataCollector.Core.Domain;

/// <summary>Persönliche Angaben eines Kontos für die Auswertung. Die gespeicherten Messwerte ändern sie nicht.</summary>
public sealed record PersonalSettings
{
    public const int MaxZones = 5;

    public double? HeightCm { get; init; }

    public int? BirthYear { get; init; }

    public BmiFormula BmiFormula { get; init; }

    /// <summary>null heißt: eigene Grenzen, wenn die Konfiguration welche nennt, sonst WHO.</summary>
    public BmiScale? BmiScale { get; init; }

    /// <summary>Ob für das Gewicht die Grenzen gelten, die sich aus BMI-Skala und Größe ergeben. Eigene Grenzen gehen vor.</summary>
    public bool WeightFromBmi { get; init; } = true;

    public PeriodMethod PeriodMethod { get; init; }

    public FertileMethod FertileMethod { get; init; }

    public OvulationMethod OvulationMethod { get; init; }

    public int LutealDays { get; init; } = OvulationCalculator.DefaultLutealDays;

    /// <summary>Der Puls, ab dem jede Zone beginnt. null heißt: wie in der Konfiguration.</summary>
    public IReadOnlyList<double>? HeartRateZones { get; init; }

    /// <summary>Eigene Richtwerte nach Messreihe. Was fehlt, kommt aus der Konfiguration.</summary>
    public IReadOnlyDictionary<string, Limits> Limits { get; init; } = new Dictionary<string, Limits>();

    /// <returns>Was nicht stimmt, null wenn alles passt.</returns>
    public string? FindError(int currentYear)
    {
        if (HeightCm is { } height && height is not (>= 50 and <= 250))
        {
            return "Die Größe muss zwischen 50 und 250 cm liegen.";
        }

        if (BirthYear is { } year && (year > currentYear || year < currentYear - 120))
        {
            return "Das Geburtsjahr stimmt nicht.";
        }

        if (!Enum.IsDefined(BmiFormula) || (BmiScale is { } scale && !Enum.IsDefined(scale))
            || !Enum.IsDefined(OvulationMethod) || !Enum.IsDefined(PeriodMethod) || !Enum.IsDefined(FertileMethod))
        {
            return "Diese Auswahl gibt es nicht.";
        }

        if (BmiFormula == BmiFormula.Trefethen && HeightCm is null)
        {
            return "Für den BMI nach Trefethen fehlt die Größe.";
        }

        if (BmiScale is { } chosen && BodyMassIndex.DependsOnAge(chosen) && BirthYear is null)
        {
            return "Für diese BMI-Skala fehlt das Geburtsjahr.";
        }

        if (LutealDays is < 7 or > 20)
        {
            return "Zwischen Eisprung und nächstem Beginn müssen 7 bis 20 Tage liegen.";
        }

        if (HeartRateZones is not null && !AreZonesValid(HeartRateZones))
        {
            return $"Die Pulszonen brauchen höchstens {MaxZones} aufsteigende Werte.";
        }

        return Limits.FirstOrDefault(l => l.Value is not { IsValid: true }) is { Key: { } key }
            ? $"Bei „{key}“ müssen die Werte von der unteren Grenze bis zur oberen Grenze ansteigen."
            : null;
    }

    public static bool AreZonesValid(IReadOnlyList<double> zones)
    {
        ArgumentNullException.ThrowIfNull(zones);
        return zones.Count <= MaxZones && zones.All(z => z is > 0 and < 300) && zones.Zip(zones.Skip(1)).All(z => z.First < z.Second);
    }
}
