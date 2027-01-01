namespace HealthDataCollector.Core.Domain;

public static class CycleKeys
{
    /// <summary>Steht am ersten Tag des Zyklus.</summary>
    public const string Length = "cycle_length_actual";

    /// <summary>Steht am Tag des Eisprungs, der Wert ist der Zyklustag.</summary>
    public const string Ovulation = "ovulation_calculated";

    /// <summary>Wie <see cref="Ovulation"/>, aber von der Person eingetragen.</summary>
    public const string ConfirmedOvulation = "ovulation_confirmed";

    public const string Bleeding = "bleeding_day";

    /// <summary>Steht am ersten Tag des Zyklus.</summary>
    public const string BleedingLength = "bleeding_length";

    public const string Temperature = "basal_body_temperature";
    public const string Mucus = "cervical_mucus";
    public const string CervixOpening = "cervix_opening";
    public const string CervixFirmness = "cervix_firmness";
}

/// <summary>Messreihen, die jede Zyklus-App liefert oder die der Collector selbst berechnet.</summary>
public static class CycleMetrics
{
    public const string Group = "Zyklus";

    public static Metric Ovulation { get; } = new(CycleKeys.Ovulation, "Eisprung, berechnet für Zyklustag", "Tag", Aggregation.Average);

    public static Metric Length { get; } = new(CycleKeys.Length, "Zykluslänge", "Tage", Aggregation.Average);

    public static Metric BleedingLength { get; } = new(CycleKeys.BleedingLength, "Dauer der Blutung", "Tage", Aggregation.Average);
}

public enum OvulationMethod
{
    /// <summary>So, wie die App gerechnet hat, aus der die Daten stammen.</summary>
    App,

    /// <summary>Eine feste, selbst gewählte Zahl Tage vor dem nächsten Beginn.</summary>
    FixedDays,

    /// <summary>Je nach Länge des Zyklus, nach Bull et al. 2019.</summary>
    ByCycleLength,

    /// <summary>Der Durchschnitt der zuletzt eingetragenen Eisprünge, wie in Mensinator.</summary>
    PersonalAverage,

    /// <summary>Aus Temperatur und Zervixschleim oder Muttermund, siehe <see cref="Symptothermal"/>.</summary>
    Symptothermal,
}

public static class OvulationCalculator
{
    public const int DefaultLutealDays = 14;

    /// <summary>So viele eingetragene Eisprünge nutzt Mensinator höchstens und mindestens.</summary>
    private const int MostConfirmed = 5;
    private const int FewestConfirmed = 2;

    /// <summary>Mittelwerte aus 612.613 Zyklen (npj Digital Medicine 2, 83), gerundet: bis zu dieser Länge, so viele Tage danach.</summary>
    private static readonly (int MaximumLength, int LutealDays)[] Averages = [(20, 8), (24, 11), (30, 12)];

    private const int LutealDaysOfLongCycles = 13;

    /// <returns>Der Zyklustag des Eisprungs, null bei zu kurzen Zyklen.</returns>
    public static int? CycleDay(int cycleLength, int lutealDays) => cycleLength > lutealDays ? cycleLength - lutealDays : null;

    public static int LutealDaysFor(int cycleLength) =>
        Averages.Where(a => cycleLength <= a.MaximumLength).Select(a => a.LutealDays).FirstOrDefault(LutealDaysOfLongCycles);

    /// <param name="earlier">Zyklustage der früher eingetragenen Eisprünge, die ältesten zuerst.</param>
    /// <returns>null bei weniger als zwei Einträgen oder wenn der Zyklus vorher endet.</returns>
    public static int? AverageCycleDay(IEnumerable<double> earlier, int cycleLength)
    {
        var latest = earlier.TakeLast(MostConfirmed).ToList();
        return latest.Count >= FewestConfirmed && (int)latest.Average() is var day && day <= cycleLength ? day : null;
    }
}
