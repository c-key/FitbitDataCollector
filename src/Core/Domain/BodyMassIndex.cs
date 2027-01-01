namespace HealthDataCollector.Core.Domain;

public enum BmiFormula
{
    /// <summary>Gewicht durch Größe im Quadrat, so liefern es alle Quellen.</summary>
    Classic,

    /// <summary>1,3 × Gewicht durch Größe hoch 2,5, vorgeschlagen von Nick Trefethen.</summary>
    Trefethen,
}

/// <summary>Womit der BMI verglichen wird.</summary>
public enum BmiScale
{
    /// <summary>WHO für Erwachsene.</summary>
    Who,

    /// <summary>Niedrigere Schwellen der WHO für Menschen asiatischer Herkunft.</summary>
    WhoAsia,

    /// <summary>Wünschenswerter Bereich nach Alter, National Research Council 1989.</summary>
    Age,

    /// <summary>Deutsche Gesellschaft für Ernährung 1992, Frauen.</summary>
    DgeWomen,

    /// <summary>Deutsche Gesellschaft für Ernährung 1992, Männer.</summary>
    DgeMen,

    /// <summary>Wachstumskurven der WHO von 2007 für 5 bis 18 Jahre, 15. bis 85. Perzentil, Mädchen.</summary>
    WhoGirls,

    /// <summary>Wie <see cref="WhoGirls"/>, Jungen.</summary>
    WhoBoys,

    /// <summary>International Obesity Task Force 2012 für 2 bis 17 Jahre, entspricht 18,5 und 25 bei Erwachsenen, Mädchen.</summary>
    IotfGirls,

    /// <summary>Wie <see cref="IotfGirls"/>, Jungen.</summary>
    IotfBoys,

    /// <summary>Selbst eingetragene Grenzen.</summary>
    Custom,
}

public static class BodyMassIndex
{
    public const string Key = "bmi";

    private const int YoungestAge = 19;
    private const int YoungestWho = 5;
    private const int YoungestIotf = 2;

    /// <summary>Ein Bereich je Lebensjahr: der niedrigste Wert der unteren und der höchste der oberen Kurve in diesem Jahr.</summary>
    private static readonly (double Low, double High)[] WhoGirls =
    [
        (13.8, 17.1), (13.8, 17.3), (13.9, 17.8), (14.1, 18.4), (14.4, 19.1), (14.8, 19.9), (15.3, 20.8),
        (15.9, 21.8), (16.5, 22.8), (17.2, 23.6), (17.7, 24.2), (18.1, 24.6), (18.3, 24.9), (18.5, 25),
    ];

    private static readonly (double Low, double High)[] WhoBoys =
    [
        (14, 16.8), (14, 17.1), (14.2, 17.5), (14.4, 17.9), (14.6, 18.5), (14.9, 19.2), (15.3, 20),
        (15.7, 20.9), (16.3, 21.8), (16.9, 22.7), (17.6, 23.6), (18.2, 24.3), (18.7, 25), (19.2, 25.5),
    ];

    private static readonly (double Low, double High)[] IotfGirls =
    [
        (14.96, 18.09), (14.60, 17.64), (14.30, 17.35), (14.04, 17.23), (13.85, 17.33), (13.83, 17.69), (14.00, 18.28), (14.26, 18.99),
        (14.58, 19.78), (15.03, 20.66), (15.59, 21.59), (16.23, 22.49), (16.86, 23.27), (17.43, 23.89), (17.90, 24.34), (18.24, 24.70),
    ];

    private static readonly (double Low, double High)[] IotfBoys =
    [
        (15.24, 18.36), (14.83, 17.85), (14.51, 17.52), (14.26, 17.39), (14.06, 17.52), (14.00, 17.88), (14.13, 18.41), (14.36, 19.07),
        (14.63, 19.80), (14.96, 20.51), (15.36, 21.20), (15.84, 21.89), (16.39, 22.60), (16.98, 23.28), (17.53, 23.89), (18.04, 24.46),
    ];

    public static Metric Metric { get; } = new(Key, "BMI", "kg/m²", Aggregation.Average);

    public static double FromWeight(double kilograms, double heightCm) => kilograms / Math.Pow(heightCm / 100, 2);

    /// <summary>Rechnet den klassischen BMI um. Bei 1,69 m sind beide Werte gleich.</summary>
    public static double ToTrefethen(double classic, double heightCm) => classic * 1.3 / Math.Sqrt(heightCm / 100);

    public static bool DependsOnAge(BmiScale scale) =>
        scale is BmiScale.Age or BmiScale.WhoGirls or BmiScale.WhoBoys or BmiScale.IotfGirls or BmiScale.IotfBoys;

    /// <summary>Rechnet Grenzen für den BMI in Grenzen für das Gewicht um, auf 100 g gerundet.</summary>
    public static Limits ToWeight(Limits limits, BmiFormula formula, double heightCm)
    {
        ArgumentNullException.ThrowIfNull(limits);
        var perKilogram = FromWeight(1, heightCm) * (formula == BmiFormula.Trefethen ? ToTrefethen(1, heightCm) : 1);
        double? Convert(double? value) => value is { } bmi ? Math.Round(bmi / perKilogram, 1) : null;
        return new Limits(Convert(limits.Low), Convert(limits.LowWarning), Convert(limits.HighWarning), Convert(limits.High));
    }

    /// <param name="age">Nur für Skalen, die vom Alter abhängen. Wo eine Tabelle das Alter nicht nennt, gibt es keinen Bereich.</param>
    public static Limits LimitsFor(BmiScale scale, int? age) => scale switch
    {
        BmiScale.Who => new Limits(Low: 18.5, HighWarning: 25, High: 30),
        BmiScale.WhoAsia => new Limits(Low: 18.5, HighWarning: 23, High: 27.5),
        BmiScale.DgeWomen => new Limits(Low: 19, HighWarning: 24, High: 30),
        BmiScale.DgeMen => new Limits(Low: 20, HighWarning: 25, High: 30),
        BmiScale.Age when age >= YoungestAge => ForAge(age.Value),
        BmiScale.WhoGirls => ForChild(WhoGirls, YoungestWho, age),
        BmiScale.WhoBoys => ForChild(WhoBoys, YoungestWho, age),
        BmiScale.IotfGirls => ForChild(IotfGirls, YoungestIotf, age),
        BmiScale.IotfBoys => ForChild(IotfBoys, YoungestIotf, age),
        _ => Limits.None,
    };

    /// <summary>Nach der letzten Zeile der Tabelle gilt die Skala für Erwachsene.</summary>
    private static Limits ForChild((double Low, double High)[] table, int youngest, int? age) => (age - youngest) switch
    {
        null or < 0 => Limits.None,
        { } row when row < table.Length => new Limits(LowWarning: table[row].Low, HighWarning: table[row].High),
        _ => LimitsFor(BmiScale.Who, age),
    };

    /// <summary>Ab 25 Jahren steigt der Bereich alle zehn Jahre um eins. Die Tabelle nennt keine Grenze für starkes Übergewicht.</summary>
    private static Limits ForAge(int age)
    {
        var lowest = age < 25 ? 19 : Math.Min(20 + ((age - 25) / 10), 24);
        return new Limits(LowWarning: lowest, HighWarning: lowest + 5);
    }
}
