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

    /// <summary>Selbst eingetragene Grenzen.</summary>
    Custom,
}

public static class BodyMassIndex
{
    public const string Key = "bmi";

    private const int YoungestAge = 19;

    /// <summary>Rechnet den klassischen BMI um. Bei 1,69 m sind beide Werte gleich.</summary>
    public static double ToTrefethen(double classic, double heightCm) => classic * 1.3 / Math.Sqrt(heightCm / 100);

    /// <param name="age">Nur für die Skala nach Alter. Unter 19 Jahren gibt es dort keinen Bereich.</param>
    public static Limits LimitsFor(BmiScale scale, int? age) => scale switch
    {
        BmiScale.Who => new Limits(Low: 18.5, HighWarning: 25, High: 30),
        BmiScale.WhoAsia => new Limits(Low: 18.5, HighWarning: 23, High: 27.5),
        BmiScale.DgeWomen => new Limits(Low: 19, HighWarning: 24, High: 30),
        BmiScale.DgeMen => new Limits(Low: 20, HighWarning: 25, High: 30),
        BmiScale.Age when age >= YoungestAge => ForAge(age.Value),
        _ => Limits.None,
    };

    /// <summary>Ab 25 Jahren steigt der Bereich alle zehn Jahre um eins. Die Tabelle nennt keine Grenze für starkes Übergewicht.</summary>
    private static Limits ForAge(int age)
    {
        var lowest = age < 25 ? 19 : Math.Min(20 + ((age - 25) / 10), 24);
        return new Limits(LowWarning: lowest, HighWarning: lowest + 5);
    }
}
