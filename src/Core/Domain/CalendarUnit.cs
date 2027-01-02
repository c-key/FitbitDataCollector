namespace HealthDataCollector.Core.Domain;

/// <summary>Worauf sich ein Balken bezieht.</summary>
public enum CalendarUnit
{
    Day,

    /// <summary>Ab Montag.</summary>
    Week,
    Month,
}

public static class CalendarUnits
{
    /// <summary>Ein Diagramm ist auf dem Handy etwa 300 Pixel breit. Mehr Balken wären nicht mehr zu unterscheiden.</summary>
    private const int MostDays = 100;
    private const int MostDaysInWeeks = 550;

    public static CalendarUnit For(DayRange range) => (range.End.DayNumber - range.Start.DayNumber) switch
    {
        <= MostDays => CalendarUnit.Day,
        <= MostDaysInWeeks => CalendarUnit.Week,
        _ => CalendarUnit.Month,
    };

    public static DateOnly StartOf(this CalendarUnit unit, DateOnly day) => unit switch
    {
        CalendarUnit.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        CalendarUnit.Month => new DateOnly(day.Year, day.Month, 1),
        _ => day,
    };

    public static DateOnly Next(this CalendarUnit unit, DateOnly start) => unit switch
    {
        CalendarUnit.Week => start.AddDays(7),
        CalendarUnit.Month => start.AddMonths(1),
        _ => start.AddDays(1),
    };

    /// <summary>Erweitert auf ganze Wochen oder Monate, sonst wäre der Balken am Rand zu klein.</summary>
    public static DayRange Widen(this CalendarUnit unit, DayRange range) =>
        range.IsEmpty ? range : new DayRange(unit.StartOf(range.Start), unit.Next(unit.StartOf(range.End.AddDays(-1))));
}
