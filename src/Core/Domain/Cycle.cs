namespace HealthDataCollector.Core.Domain;

public static class CycleKeys
{
    /// <summary>Steht am ersten Tag des Zyklus.</summary>
    public const string Length = "cycle_length_actual";

    /// <summary>Steht am Tag des Eisprungs, der Wert ist der Zyklustag.</summary>
    public const string Ovulation = "ovulation_calculated";
}

/// <summary>Wie viele Tage vom Eisprung bis zum nächsten Beginn vergehen.</summary>
public enum OvulationMethod
{
    /// <summary>So, wie die App gerechnet hat, aus der die Daten stammen.</summary>
    App,

    /// <summary>Eine feste, selbst gewählte Zahl Tage.</summary>
    FixedDays,

    /// <summary>Je nach Länge des Zyklus, nach Bull et al. 2019.</summary>
    ByCycleLength,
}

public static class OvulationCalculator
{
    public const int DefaultLutealDays = 14;

    /// <summary>Mittelwerte aus 612.613 Zyklen (npj Digital Medicine 2, 83), gerundet: bis zu dieser Länge, so viele Tage danach.</summary>
    private static readonly (int MaximumLength, int LutealDays)[] Averages = [(20, 8), (24, 11), (30, 12)];

    private const int LutealDaysOfLongCycles = 13;

    /// <returns>Der Zyklustag des Eisprungs, null bei zu kurzen Zyklen.</returns>
    public static int? CycleDay(OvulationMethod method, int cycleLength, int fixedLutealDays)
    {
        var luteal = method == OvulationMethod.ByCycleLength
            ? Averages.Where(a => cycleLength <= a.MaximumLength).Select(a => a.LutealDays).FirstOrDefault(LutealDaysOfLongCycles)
            : fixedLutealDays;
        return cycleLength > luteal ? cycleLength - luteal : null;
    }
}
