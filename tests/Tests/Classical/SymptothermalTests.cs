using System.Globalization;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Tests.Classical;

/// <summary>Ein Zeichen je Tag, der Strich heißt: nicht beobachtet.</summary>
public class SymptothermalTests
{
    private const string Low = "36.4 36.4 36.4 36.4 36.4 36.4";
    private const string Mucus = "0 0 1 2 4 4 1 1 1 1";

    [Theory]
    [InlineData("36.6 36.6 36.6", 6)]
    [InlineData("36.45 36.45 36.6", 6)]
    // Erste Ausnahme: Die dritte Messung liegt keine 0,2 höher, dann zählt eine vierte.
    [InlineData("36.5 36.5 36.5 36.45", 6)]
    [InlineData("36.5 36.5 36.5", null)]
    // Zweite Ausnahme: Eine Messung fällt zurück, dann muss die vierte 0,2 höher liegen.
    [InlineData("36.6 36.4 36.6 36.6", 6)]
    [InlineData("36.6 36.4 36.5 36.5", null)]
    [InlineData("36.6 36.6", null)]
    [InlineData("- 36.6 36.6 36.6", 7)]
    // Gerundet auf 0,05 ist das kein Anstieg.
    [InlineData("36.42 36.42 36.42", null)]
    public void Three_higher_temperatures_follow_six_lower_ones(string rise, int? expected) =>
        Assert.Equal(expected, Find($"{Low} {rise}", $"{Mucus} 1"));

    [Theory]
    [InlineData("0 0 1 1 1 1 1 1 1")]
    [InlineData("0 0 1 2 4 4 1 1 -")]
    [InlineData("0 0 1 2 4 4 1 4 1")]
    [InlineData("- - - - - - - - -")]
    public void Without_a_peak_of_mucus_the_rise_does_not_count(string mucus) =>
        Assert.Null(Find($"{Low} 36.6 36.6 36.6", mucus));

    [Theory]
    [InlineData("0 0 1 2 2 1 0 0 0", 6)]
    [InlineData("0 0 0 0 0 0 0 0 0", null)]
    [InlineData("0 0 1 2 2 1 0 1 0", null)]
    public void A_closed_and_hard_cervix_confirms_as_well(string cervix, int? expected) =>
        Assert.Equal(expected, Find($"{Low} 36.6 36.6 36.6", "", cervix));

    /// <returns>Der Zyklustag.</returns>
    private static int? Find(string temperatures, string mucus, string cervix = "")
    {
        var start = new DateOnly(2026, 6, 1);
        var (t, m, c) = (Parse(temperatures), Parse(mucus), Parse(cervix));
        var days = Enumerable.Range(0, t.Count)
            .Select(i => new BodySigns(start.AddDays(i), t[i], m.ElementAtOrDefault(i), c.ElementAtOrDefault(i), c.ElementAtOrDefault(i) is { } opening ? Math.Min(opening, 1) : null))
            .ToList();
        return Symptothermal.FindOvulation(days) is { } day ? day.DayNumber - start.DayNumber + 1 : null;
    }

    private static List<double?> Parse(string values) =>
        [.. values.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => v == "-" ? (double?)null : double.Parse(v, CultureInfo.InvariantCulture))];
}
