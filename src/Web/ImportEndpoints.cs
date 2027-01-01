using HealthDataCollector.Core.Ports;
using HealthDataCollector.Import;
using Microsoft.AspNetCore.Http.Features;

namespace HealthDataCollector.Web;

/// <summary>Einlesen von Exportdateien anderer Apps und Auswahl der Quelle je Messreihe.</summary>
internal static class ImportEndpoints
{
    /// <summary>So viel nimmt Kestrel ab Werk an. Ohne Fotos bleiben die Exporte weit darunter.</summary>
    private const int MaxUploadBytes = 30_000_000;

    public static void MapImport(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/accounts/{accountId}");
        api.MapPost("/import", ImportAsync);
        api.MapPut("/metrics/{key}/source", (Account account, string key, PreferredSource request) =>
        {
            if (!account.Queries.GetSources().Any(s => s.MetricKey == key && s.Source == request.Source))
            {
                return Results.NotFound();
            }

            account.Archive.PreferSource(key, request.Source!);
            return Results.NoContent();
        });
    }

    private static async Task<IResult> ImportAsync(
        Account account, HealthFileImporter importer, HttpRequest request, TimeProvider time, CancellationToken cancellationToken)
    {
        if (request.ContentLength > MaxUploadBytes)
        {
            return Refuse("Die Datei ist größer als 30 MB. Exportiere sie ohne Fotos und Anhänge.");
        }

        if (!request.HasFormContentType)
        {
            return Refuse("Die Datei fehlt.");
        }

        // Gesundheitsdaten sollen nicht als Zwischendatei im Temp-Ordner landen.
        var form = await request.ReadFormAsync(new FormOptions { MemoryBufferThreshold = MaxUploadBytes }, cancellationToken);
        if (form.Files["file"] is not { Length: > 0 } upload)
        {
            return Refuse("Die Datei fehlt.");
        }

        try
        {
            await using var content = upload.OpenReadStream();
            var profile = form.TryGetValue("profile", out var chosen) ? chosen.ToString() : null;
            var file = importer.Read(content, form["password"], profile, time.LocalTimeZone);
            if (file.Points.Count == 0 && file.Notes.Count == 0)
            {
                return Refuse($"Die Datei aus {file.Source} enthält keine Werte, die sich übernehmen lassen.");
            }

            account.Archive.ReplaceImport(file.Source, file.Points, file.Notes);
            var days = file.Points.Select(p => p.Day).Concat(file.Notes.Select(n => DateOnly.FromDateTime(n.LocalTime))).ToList();
            return Results.Ok(new
            {
                file.Source,
                Values = file.Points.Sum(p => p.Values.Count),
                Metrics = file.Points.SelectMany(p => p.Values).Select(v => v.MetricKey).Distinct(),
                Notes = file.Notes.Count,
                FirstDay = days.Min(),
                LastDay = days.Max(),
                file.SkippedRows,
                file.Hints,
            });
        }
        catch (ProfileRequiredException exception)
        {
            return Results.Ok(new { exception.Profiles });
        }
        catch (ImportException exception)
        {
            return Refuse(exception.Message);
        }
    }

    private static IResult Refuse(string error) => Results.BadRequest(new { error });

    internal sealed record PreferredSource(string? Source);
}
