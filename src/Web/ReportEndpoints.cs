using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Web;

/// <summary>Wochenbericht, Zusammenhänge und Wochentage eines Kontos. Berechnet wird beim Aufruf, gespeichert wird nichts.</summary>
internal static class ReportEndpoints
{
    private const int FewestDays = 30;
    private const int MostDays = 3660;
    private static readonly DateOnly FirstDay = new(2000, 1, 1);

    public static void MapReport(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/accounts/{accountId}/report");
        api.MapGet("/week", (Account account, TimeProvider time, DateOnly? day) =>
        {
            // Montags gibt es in der laufenden Woche noch keinen vollständigen Tag, deshalb führt „gestern“ zur richtigen Woche.
            var today = Today(time);
            var wanted = day ?? WeekReport.StartOfWeek(today).AddDays(-1);
            return wanted < FirstDay || wanted >= today
                ? Results.BadRequest(new { error = "Für diese Woche gibt es noch keinen Bericht." })
                : Results.Ok(new { Week = account.Week.Get(wanted, today), LastWeek = WeekReport.StartOfWeek(today.AddDays(-1)) });
        });
        api.MapGet("/relations", (Account account, TimeProvider time, int days) => account.Relations.Find(LastDays(time, days)));
        api.MapGet("/relation", (Account account, TimeProvider time, string influence, string outcome, bool nextDay, int days) =>
            account.Relations.Compare(influence, outcome, nextDay, LastDays(time, days)) is { } result
                ? Results.Ok(new { result.Relation, result.Points })
                : Results.NotFound());
        api.MapGet("/weekdays", (Account account, TimeProvider time, string metric, int days) =>
            account.Relations.GetWeekdays(metric, LastDays(time, days)) is { } result
                ? Results.Ok(new { result.Metric, result.Days })
                : Results.NotFound());
    }

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    /// <summary>Endet gestern, denn der laufende Tag ist unvollständig.</summary>
    private static DayRange LastDays(TimeProvider time, int days)
    {
        var today = Today(time);
        return new DayRange(today.AddDays(-Math.Clamp(days, FewestDays, MostDays)), today);
    }
}
