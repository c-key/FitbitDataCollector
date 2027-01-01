namespace HealthDataCollector.Core.Domain;

/// <summary>
/// Lückenlos abgerufener Zeitraum eines Datentyps. Er wächst in beide Richtungen:
/// nach vorn mit neuen Tagen, nach hinten beim Nachladen der Historie.
/// </summary>
public sealed record SyncProgress(DateOnly From, DateOnly Until)
{
    /// <summary>So weit zurück sucht ein Lauf höchstens nach Daten, die die Uhr verspätet hochgeladen hat.</summary>
    public const int MaxLookbackDays = 90;

    /// <summary>Der erste Abruf eines Kontos holt die letzten Wochen aller Datentypen, bevor die Historie folgt.</summary>
    public static DayRange FirstRange(DateOnly today, DateOnly historyStart)
    {
        var start = today.AddDays(-MaxLookbackDays);
        return new DayRange(start < historyStart ? historyStart : start, today.AddDays(1));
    }

    public static SyncProgress StartingAt(DateOnly today) => new(today, today);

    /// <summary>
    /// Zeitraum für den nächsten Lauf. Der erste Lauf eines Tages liest <paramref name="lateDataDays"/> Tage zusätzlich,
    /// weil die Quelle Daten nachliefert und Schlafdaten ändert. Weitere Läufe am selben Tag holen nur das Neue.
    /// </summary>
    /// <param name="lastDayWithData">
    /// Lag die Uhr tagelang ohne Verbindung, kommen die Daten dieser Tage nachträglich.
    /// Deshalb beginnt der Abruf beim letzten Tag mit Daten und nicht beim letzten Lauf.
    /// Liegt dieser Tag zu lange zurück oder gab es nie Daten, zeichnet das Gerät den Datentyp nicht auf.
    /// </param>
    public DayRange RecentRange(DateOnly today, DateOnly? lastDayWithData, int lateDataDays)
    {
        var start = lastDayWithData is { } last && last >= today.AddDays(-MaxLookbackDays) && last < Until ? last : Until;
        return new DayRange(start.AddDays(Until < today ? -lateDataDays : 0), today.AddDays(1));
    }

    public DayRange HistoryRange(DateOnly historyStart) => new(historyStart, From);

    public SyncProgress Include(DayRange fetched, DateOnly today)
    {
        var lastDay = fetched.End.AddDays(-1);
        lastDay = lastDay > today ? today : lastDay;
        return new SyncProgress(
            fetched.Start < From ? fetched.Start : From,
            lastDay > Until ? lastDay : Until);
    }
}
