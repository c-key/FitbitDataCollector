using System.Globalization;
using System.Text;
using System.Xml;
using HealthDataCollector.Core.Application;
using HealthDataCollector.Core.Domain;
using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Web;

/// <summary>
/// Lese-API für die Oberfläche und eigene Auswertungen.
/// Zeiten sind Sekunden seit 1970 in Ortszeit, damit Diagramme die Uhrzeit am Messort zeigen.
/// </summary>
internal static class DataEndpoints
{
    private const int MaxRecords = 400;
    private const string EcgTypeId = "electrocardiogram";
    private const int MaxNotes = 1000;
    private const int MaxTrackPoints = 1500;
    private const int MaxStackedMetrics = 10;
    private static readonly DateOnly MinDay = new(2000, 1, 1);
    private static readonly DateOnly MaxDay = new(2200, 1, 1);

    public static void MapData(this IEndpointRouteBuilder app)
    {
        app.MapGet("/healthz", () => "ok").AllowAnonymous();

        var api = app.MapGroup("/api/accounts/{accountId}");
        api.MapGet("/status", GetStatusAsync);
        api.MapPost("/sync", (Account account) =>
        {
            account.RequestRun();
            return Results.Accepted();
        });
        api.MapPost("/reload", Reload);
        api.MapGet("/metrics", GetMetrics);
        api.MapGet("/cadences", (Account account) => account.Queries.GetCadences());
        api.MapGet("/series", GetSeries);
        api.MapGet("/stack", GetStack);
        api.MapGet("/year", GetYear);
        api.MapGet("/sleep", GetSleep);
        api.MapGet("/exercises", GetExercises);
        api.MapGet("/notes", GetNotes);
        api.MapGet("/ecgs", GetElectrocardiograms);
        api.MapGet("/rhythm", GetRhythmNotifications);
        api.MapGet("/ecg", (Account account, string name) => FindElectrocardiogram(account, name) is { } ecg
            ? Results.Ok(new { Start = ToSeconds(ecg.Start), ecg.Result, ecg.AverageHeartRate, ecg.Device, ecg.Hertz, ecg.Millivolts })
            : Results.NotFound());
        api.MapGet("/ecg.csv", ExportElectrocardiogram);
        api.MapGet("/cycle", (Account account, TimeProvider time) =>
        {
            var outlook = account.Cycle.Get(Today(time));
            return new { Outlook = outlook, History = outlook is null ? null : account.Cycle.GetHistory() };
        });
        api.MapGet("/track/shape", GetTrackShape);
        api.MapGet("/track", (Account account, string name) => account.Queries.GetTrack(name) is { } tcx
            ? Results.File(Encoding.UTF8.GetBytes(tcx), "application/vnd.garmin.tcx+xml", "training.tcx")
            : Results.NotFound());
        api.MapGet("/export.csv", Export);
        api.MapPost("/database", DownloadDatabaseAsync);
    }

    /// <summary>Ruft einen Zeitraum erneut ab, zum Beispiel weil die Quelle alte Werte geändert hat.</summary>
    private static IResult Reload(Account account, ReloadRequest request, TimeProvider time)
    {
        var today = Today(time);
        if (request.From > request.To || request.From < MinDay || request.To > today)
        {
            return Results.BadRequest(new { error = "Der Zeitraum muss in der Vergangenheit liegen und mit dem früheren Tag beginnen." });
        }

        string[] types = [.. account.Source.DataTypes.Select(t => t.Id).Where(id => request.DataType is null || id == request.DataType)];
        if (types.Length == 0)
        {
            return Results.BadRequest(new { error = "Diesen Datentyp gibt es nicht." });
        }

        return account.TryReload(new DayRange(request.From, request.To.AddDays(1)), types)
            ? Results.Accepted()
            : Results.Json(new { error = "Ein anderer Zeitraum wird noch geladen. Bitte danach noch einmal versuchen." }, statusCode: StatusCodes.Status409Conflict);
    }

    private static async Task<object> GetStatusAsync(Account account, CancellationToken cancellationToken)
    {
        var granted = (await account.Source.GetGrantedTypesAsync(cancellationToken)).Select(t => t.Id).ToHashSet();
        var outcomes = account.Queries.GetOutcomes().ToDictionary(o => o.DataTypeId);
        return new
        {
            Connected = granted.Count > 0,
            LoginExpired = account.Connection.IsExpired,
            CurrentStep = account.CurrentStep is { } step
                ? new { Phase = step.Phase.ToString(), step.DataTypeId, From = step.Range?.Start, Until = step.Range?.End.AddDays(-1), step.Percent }
                : null,
            account.HistoryStart,
            LastRun = account.LastRun is { } run ? new { run.At, Outcome = run.Outcome?.ToString() ?? "Failed", run.RetryAt } : null,
            Types = account.Source.DataTypes.Select(t => new
            {
                t.Id,
                t.Group,
                Beta = t.IsBeta,
                Granted = granted.Contains(t.Id),
                outcomes.GetValueOrDefault(t.Id)?.From,
                outcomes.GetValueOrDefault(t.Id)?.Until,
                outcomes.GetValueOrDefault(t.Id)?.LastSuccess,
                outcomes.GetValueOrDefault(t.Id)?.LastError,
            }),
        };
    }

    private static object GetMetrics(Account account)
    {
        var beta = account.Source.DataTypes.Where(t => t.IsBeta).SelectMany(t => t.Metrics).Select(m => m.Key).ToHashSet();
        var sources = account.Queries.GetSources().ToLookup(s => s.MetricKey);
        return account.Queries.GetMetrics().Select(m => new
        {
            m.Metric.Key,
            m.Metric.Label,
            m.Metric.Unit,
            m.Group,
            Beta = m.Source == account.Kind.ToString() && beta.Contains(m.Metric.Key),
            m.Source,
            Sources = sources[m.Metric.Key].Select(s => new { s.Source, s.IsImported, s.FirstDay, s.LastDay }),
            m.FirstDay,
            m.LastDay,
            m.LastDayValue,
        });
    }

    private static IResult GetSeries(
        Account account, ChartLimits limits, TimeProvider time, string metric, long from, long to, int? points, string? source)
    {
        if (!TryGetRange(from, to, out _))
        {
            return InvalidRange();
        }

        var settings = account.Settings.Load();
        var chart = account.Charts.GetSeries(metric, FromSeconds(from), FromSeconds(to), Math.Clamp(points ?? 800, 10, 5000), Today(time), source);
        if (chart is null)
        {
            return Results.NotFound();
        }

        var series = chart.Series;
        var sources = series.Points.Select(p => p.Source).Distinct().ToList();
        return Results.Ok(new
        {
            series.Metric.Key,
            series.Metric.Label,
            series.Metric.Unit,
            Aggregation = series.Metric.Aggregation.ToString(),
            series.BucketSeconds,
            Period = chart.Unit?.ToString(),
            chart.IsTotal,
            LongestGap = chart.LongestGap?.TotalSeconds,
            chart.Summary,
            chart.TrendDays,
            Trend = chart.Trend.Select(v => v is { } value ? Math.Round(value, 3) : (double?)null),
            Limits = limits.For(metric, settings),
            Zones = limits.ZonesFor(metric, settings),
            Time = series.Points.Select(p => ToSeconds(p.LocalTime)),
            Value = series.Points.Select(p => Math.Round(p.Value, 3)),
            Min = series.Points.Select(p => Math.Round(p.Min, 3)),
            Max = series.Points.Select(p => Math.Round(p.Max, 3)),
            Sources = sources,
            // Je Punkt die Stelle in Sources. Bei nur einer Quelle wäre das immer 0.
            SourceIndex = sources.Count > 1 ? series.Points.Select(p => sources.IndexOf(p.Source)) : [],
        });
    }

    private static IResult GetStack(Account account, TimeProvider time, string[] metric, long from, long to)
    {
        if (!TryGetRange(from, to, out var range) || metric.Length is 0 or > MaxStackedMetrics)
        {
            return InvalidRange();
        }

        var stack = account.Charts.GetStack(metric, range, Today(time));
        return Results.Ok(new
        {
            Period = stack.Unit.ToString(),
            stack.IsTotal,
            Time = stack.Bars.Select(b => ToSeconds(b.Start.ToDateTime(TimeOnly.MinValue))),
            Totals = stack.Totals.Select(t => Math.Round(t, 3)),
            Values = metric.Select((_, i) => stack.Bars.Select(b => Math.Round(b.Values[i], 3))),
        });
    }

    private static IResult GetYear(Account account, string metric, int year)
    {
        if (year < MinDay.Year || year >= MaxDay.Year)
        {
            return InvalidRange();
        }

        var found = account.Charts.GetYear(metric, year);
        return Results.Ok(new { Days = found.Days.Select(d => new { d.Day, Value = Math.Round(d.Value, 3) }), Steps = found.Steps.Select(s => Math.Round(s, 3)) });
    }

    private static IResult GetNotes(Account account, long from, long to) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(account.Queries.GetNotes(range, MaxNotes).Select(n => new { Time = ToSeconds(n.LocalTime), n.Topic, n.Text, n.Source }));

    private static IResult GetSleep(Account account, long from, long to) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(
                from stored in account.Queries.GetRecords("sleep", range, MaxRecords)
                let s = account.Records.ReadSleep(stored)
                where s is not null
                select new
                {
                    Start = ToSeconds(s.Start),
                    End = ToSeconds(s.End),
                    stored.OffsetMinutes,
                    s.IsNap,
                    s.MinutesAsleep,
                    Stages = s.Stages.Select(stage => new
                    {
                        Start = ToSeconds(stage.Start),
                        End = ToSeconds(stage.End),
                        Kind = stage.Kind.ToString(),
                    }),
                    Totals = s.Totals.Select(total => new { Kind = total.Kind.ToString(), total.Minutes }),
                });

    private static IResult GetExercises(Account account, long from, long to) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(
                from stored in account.Queries.GetRecords("exercise", range, MaxRecords)
                let exercise = account.Records.ReadExercise(stored)
                where exercise is not null
                select new
                {
                    Start = ToSeconds(exercise.Start),
                    End = ToSeconds(stored.LocalEnd),
                    stored.OffsetMinutes,
                    exercise.Title,
                    exercise.Minutes,
                    exercise.DistanceKm,
                    exercise.Calories,
                    exercise.AverageHeartRate,
                    Track = stored.HasTrack ? stored.Name : null,
                });

    private static IResult GetTrackShape(Account account, string name)
    {
        if (account.Queries.GetTrack(name) is not { } tcx)
        {
            return Results.NotFound();
        }

        try
        {
            return Results.Ok(TrackShape.Create(TcxDocument.Read(tcx), MaxTrackPoints));
        }
        catch (XmlException)
        {
            return Results.BadRequest(new { error = "Die gespeicherte Strecke ist nicht lesbar." });
        }
    }

    private static IResult GetElectrocardiograms(Account account, long from, long to) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(
                from stored in account.Queries.GetRecords(EcgTypeId, range, MaxRecords)
                let ecg = account.Records.ReadElectrocardiogram(stored)
                where ecg is not null
                select new { stored.Name, Start = ToSeconds(ecg.Start), ecg.Result, ecg.AverageHeartRate, ecg.Seconds });

    private static IResult GetRhythmNotifications(Account account, long from, long to) =>
        !TryGetRange(from, to, out var range)
            ? InvalidRange()
            : Results.Ok(
                from stored in account.Queries.GetRecords("irregular-rhythm-notification", range, MaxRecords)
                let found = account.Records.ReadRhythmNotification(stored)
                where found is not null
                select new
                {
                    Start = ToSeconds(found.Start),
                    End = ToSeconds(found.End),
                    found.Windows,
                    found.LowestHeartRate,
                    found.HighestHeartRate,
                    found.Device,
                });

    private static Electrocardiogram? FindElectrocardiogram(Account account, string name) =>
        account.Queries.GetRecord(EcgTypeId, name) is { } stored ? account.Records.ReadElectrocardiogram(stored) : null;

    private static IResult ExportElectrocardiogram(Account account, string name)
    {
        if (FindElectrocardiogram(account, name) is not { Hertz: > 0 } ecg)
        {
            return Results.NotFound();
        }

        var csv = new StringBuilder("seconds,millivolts\n");
        for (var i = 0; i < ecg.Millivolts.Count; i++)
        {
            csv.Append(CultureInfo.InvariantCulture, $"{Math.Round((double)i / ecg.Hertz, 4)},{ecg.Millivolts[i]}\n");
        }

        return Results.File(Encoding.UTF8.GetBytes(csv.ToString()), "text/csv", $"ekg_{ecg.Start:yyyy-MM-dd_HH-mm}.csv");
    }

    private static IResult Export(Account account, string metric, DateOnly from, DateOnly to, string? source)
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
                await writer.WriteLineAsync($"time,{known.Metric.Key},source");
                foreach (var row in account.Queries.Export(metric, new DayRange(from, to), source))
                {
                    await writer.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"{row.Time:yyyy-MM-ddTHH:mm:sszzz},{row.Value},{row.Source}"));
                }
            },
            "text/csv",
            $"{known.Metric.Key}_{from:yyyy-MM-dd}_{to:yyyy-MM-dd}.csv");
    }

    /// <summary>Ein Formular statt JSON, damit der Browser die Datei direkt auf die Platte schreibt. Das Passwort steht so auch nicht in der Adresse.</summary>
    private static async Task<IResult> DownloadDatabaseAsync(Account account, HttpRequest request, TimeProvider time, CancellationToken cancellationToken)
    {
        if (!request.HasFormContentType)
        {
            return Results.BadRequest(new { error = "Formulardaten fehlen." });
        }

        var password = (await request.ReadFormAsync(cancellationToken))["password"].ToString();
        if (password.Length > 0 && !AccountAccess.IsAcceptable(password))
        {
            return Results.BadRequest(new { error = $"Das Passwort braucht mindestens {AccountAccess.MinPasswordLength} Zeichen." });
        }

        var name = $"health-{time.GetLocalNow():yyyy-MM-dd}";
        return password.Length > 0
            ? Results.Stream(account.Export.Create(password), "application/zip", $"{name}.zip")
            : Results.Stream(account.Export.Create(password: null), "application/vnd.sqlite3", $"{name}.db");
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

    private static DateOnly Today(TimeProvider time) => DateOnly.FromDateTime(time.GetLocalNow().DateTime);

    private static DateTime FromSeconds(long seconds) => DateTime.SpecifyKind(DateTime.UnixEpoch.AddSeconds(seconds), DateTimeKind.Unspecified);

    private static long ToSeconds(DateTime local) => (long)(local - DateTime.UnixEpoch).TotalSeconds;

    /// <param name="DataType">null für alle Datentypen.</param>
    internal sealed record ReloadRequest(DateOnly From, DateOnly To, string? DataType = null);
}
