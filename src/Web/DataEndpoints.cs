using System.Globalization;
using System.Text;
using FitbitDataCollector.Core.Domain;
using FitbitDataCollector.Core.Ports;
using FitbitDataCollector.Google;

namespace FitbitDataCollector.Web;

/// <summary>
/// Lese-API für die Oberfläche und eigene Auswertungen.
/// Zeiten sind Sekunden seit 1970 in Ortszeit, damit Diagramme die Uhrzeit am Messort zeigen.
/// </summary>
internal static class DataEndpoints
{
    private const int MaxRecords = 400;
    private static readonly DateOnly MaxDay = new(2200, 1, 1);

    public static void MapData(this IEndpointRouteBuilder app)
    {
        app.MapGet("/healthz", () => "ok").AllowAnonymous();

        app.MapGet("/api/accounts", (AccountRegistry accounts, CollectorOptions options, GoogleOptions google) => new
        {
            options.Demo,
            HasPassword = options.Password.Length > 0,
            Configured = options.Demo || google.IsConfigured,
            Accounts = accounts.All.Select(a => new { a.Id, a.Name }),
        });
        app.MapPost("/api/accounts", (NewAccount request, CollectorOptions options, AccountRegistry accounts) =>
            !options.Demo && accounts.TryAdd(request.Name, out var account)
                ? Results.Ok(new { account.Id, account.Name })
                : Results.BadRequest(new { error = "Der Name ist leer, zu lang oder schon vergeben." }));

        var api = app.MapGroup("/api/accounts/{accountId}");
        api.MapGet("/status", GetStatusAsync);
        api.MapPost("/sync", (Account account) =>
        {
            account.RequestRun();
            return Results.Accepted();
        });
        api.MapGet("/metrics", (Account account) => account.Queries.GetMetrics().Select(m => new
        {
            m.Metric.Key,
            m.Metric.Label,
            m.Metric.Unit,
            m.Group,
            m.FirstDay,
            m.LastDay,
            m.LastDayValue,
        }));
        api.MapGet("/series", GetSeries);
        api.MapGet("/sleep", GetSleep);
        api.MapGet("/exercises", GetExercises);
        api.MapGet("/track", (Account account, string name) => account.Queries.GetTrack(name) is { } tcx
            ? Results.File(Encoding.UTF8.GetBytes(tcx), "application/vnd.garmin.tcx+xml", "training.tcx")
            : Results.NotFound());
        api.MapGet("/export.csv", Export);
    }

    private static async Task<object> GetStatusAsync(Account account, CancellationToken cancellationToken)
    {
        var granted = (await account.Source.GetGrantedTypesAsync(cancellationToken)).Select(t => t.Id).ToHashSet();
        var outcomes = account.Queries.GetOutcomes().ToDictionary(o => o.DataTypeId);
        return new
        {
            Connected = granted.Count > 0,
            LoginExpired = account.Tokens.IsExpired,
            account.CurrentStep,
            LastRun = account.LastRun is { } run ? new { run.At, Outcome = run.Outcome?.ToString() ?? "Failed" } : null,
            Types = account.Source.DataTypes.Select(t => new
            {
                t.Id,
                t.Group,
                Granted = granted.Contains(t.Id),
                outcomes.GetValueOrDefault(t.Id)?.From,
                outcomes.GetValueOrDefault(t.Id)?.Until,
                outcomes.GetValueOrDefault(t.Id)?.LastSuccess,
                outcomes.GetValueOrDefault(t.Id)?.LastError,
            }),
        };
    }

    private static IResult GetSeries(Account account, string metric, long from, long to, int? points)
    {
        if (!TryGetRange(from, to, out _))
        {
            return InvalidRange();
        }

        var series = account.Queries.GetSeries(metric, FromSeconds(from), FromSeconds(to), Math.Clamp(points ?? 800, 10, 5000));
        return series is null
            ? Results.NotFound()
            : Results.Ok(new
            {
                series.Metric.Key,
                series.Metric.Label,
                series.Metric.Unit,
                Aggregation = series.Metric.Aggregation.ToString(),
                series.BucketSeconds,
                Time = series.Points.Select(p => ToSeconds(p.LocalTime)),
                Value = series.Points.Select(p => Math.Round(p.Value, 3)),
                Min = series.Points.Select(p => Math.Round(p.Min, 3)),
                Max = series.Points.Select(p => Math.Round(p.Max, 3)),
            });
    }

    private static IResult GetSleep(Account account, long from, long to, IRecordReader reader) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(account.Queries.GetRecords("sleep", range, MaxRecords).Select(reader.ReadSleep).OfType<SleepSession>().Select(s => new
            {
                Start = ToSeconds(s.Start),
                End = ToSeconds(s.End),
                s.IsNap,
                s.MinutesAsleep,
                Stages = s.Stages.Select(stage => new
                {
                    Start = ToSeconds(stage.Start),
                    End = ToSeconds(stage.End),
                    Kind = stage.Kind.ToString(),
                }),
            }));

    private static IResult GetExercises(Account account, long from, long to, IRecordReader reader) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(
                from stored in account.Queries.GetRecords("exercise", range, MaxRecords)
                let exercise = reader.ReadExercise(stored)
                where exercise is not null
                select new
                {
                    Start = ToSeconds(exercise.Start),
                    exercise.Title,
                    exercise.Minutes,
                    exercise.DistanceKm,
                    exercise.Calories,
                    exercise.AverageHeartRate,
                    Track = stored.HasTrack ? stored.Name : null,
                });

    private static IResult Export(Account account, string metric, DateOnly from, DateOnly to)
    {
        // Der Abgleich mit bekannten Messreihen hält fremde Zeichen aus dem Dateinamen heraus.
        if (account.Queries.GetMetrics().FirstOrDefault(m => m.Metric.Key == metric) is not { } known)
        {
            return Results.NotFound();
        }

        if (from >= to)
        {
            return InvalidRange();
        }

        return Results.Stream(
            async stream =>
            {
                await using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                await writer.WriteLineAsync($"time,{known.Metric.Key}");
                foreach (var row in account.Queries.Export(metric, new DayRange(from, to)))
                {
                    await writer.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{row.Time:yyyy-MM-ddTHH:mm:sszzz},{row.Value}"));
                }
            },
            "text/csv",
            $"{known.Metric.Key}_{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.csv");
    }

    private static bool TryGetRange(long from, long to, out DayRange range)
    {
        range = default;
        if (from < 0 || to <= from || to > ToSeconds(MaxDay.ToDateTime(TimeOnly.MinValue)))
        {
            return false;
        }

        range = new DayRange(DateOnly.FromDateTime(FromSeconds(from)), DateOnly.FromDateTime(FromSeconds(to - 1)).AddDays(1));
        return true;
    }

    private static IResult InvalidRange() => Results.BadRequest(new { error = "Ungültiger Zeitraum." });

    private static DateTime FromSeconds(long seconds) => DateTime.SpecifyKind(DateTime.UnixEpoch.AddSeconds(seconds), DateTimeKind.Unspecified);

    private static long ToSeconds(DateTime local) => (long)(local - DateTime.UnixEpoch).TotalSeconds;

    internal sealed record NewAccount(string? Name);
}
