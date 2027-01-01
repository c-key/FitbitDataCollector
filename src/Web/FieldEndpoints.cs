using HealthDataCollector.Core.Ports;

namespace HealthDataCollector.Web;

/// <summary>Sucht auf Knopfdruck nach Feldern, die die Quelle schickt, aber nicht beschreibt. Die Antwort enthält keine Messwerte.</summary>
internal static class FieldEndpoints
{
    public static void MapFields(this IEndpointRouteBuilder app) => app.MapPost("/api/accounts/{accountId}/fields", InspectAsync);

    private static async Task<IResult> InspectAsync(Account account, TimeProvider time, CancellationToken cancellationToken)
    {
        if (account.Inspector is not { } inspector)
        {
            return Refuse("Die Prüfung gibt es nur für Garmin.");
        }

        if (account.CurrentStep is not null)
        {
            return Refuse("Gerade läuft ein Abruf. Bitte danach noch einmal versuchen.");
        }

        if (account.LastRun?.RetryAt > time.GetUtcNow())
        {
            return Refuse("Garmin begrenzt gerade die Anfragen. Bitte nach der Pause noch einmal versuchen.");
        }

        try
        {
            var granted = await account.Source.GetGrantedTypesAsync(cancellationToken);
            if (granted.Count == 0)
            {
                return Refuse("Das Konto ist nicht mit Garmin verbunden.");
            }

            var lastDays = account.Queries.GetSources().Where(s => !s.IsImported).ToDictionary(s => s.MetricKey, s => s.LastDay);
            var yesterday = DateOnly.FromDateTime(time.GetLocalNow().DateTime).AddDays(-1);
            var types = new List<InspectedType>();
            foreach (var type in granted.Where(inspector.CanInspect))
            {
                var known = type.Metrics.Where(m => lastDays.ContainsKey(m.Key)).Select(m => lastDays[m.Key]).ToList();
                try
                {
                    var fields = await inspector.FindUndocumentedFieldsAsync(type, known.Count > 0 ? known.Max() : yesterday, cancellationToken);
                    types.Add(new InspectedType(type.Id, fields is null ? "Empty" : "Checked", fields ?? []));
                }
                catch (HealthSourceException)
                {
                    types.Add(new InspectedType(type.Id, "Failed", []));
                }
            }

            return Results.Ok(new { Types = types });
        }
        catch (ReauthorizationRequiredException)
        {
            return Refuse("Garmin hat den Schlüssel abgelehnt. Bitte das Konto neu verbinden.");
        }
        catch (Exception exception) when (ConnectFailure.Describe(exception, cancellationToken) is { } reason)
        {
            return Results.Json(new { error = $"Garmin hat nicht wie erwartet geantwortet. {reason}" }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static IResult Refuse(string error) => Results.Json(new { error }, statusCode: StatusCodes.Status409Conflict);

    private sealed record InspectedType(string Id, string State, IReadOnlyList<ResponseField> Fields);
}
