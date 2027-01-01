using HealthDataCollector.Core.Domain;

namespace HealthDataCollector.Web;

/// <summary>Persönliche Einstellungen eines Kontos für BMI, Zyklus, Richtwerte und Pulszonen.</summary>
internal static class SettingsEndpoints
{
    public static void MapSettings(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/accounts/{accountId}/settings");
        api.MapGet("", (Account account, ChartLimits limits) =>
        {
            var settings = account.Settings.Load();
            return new
            {
                Settings = settings with { BmiScale = limits.ScaleFor(settings), HeartRateZones = settings.HeartRateZones ?? limits.Zones },
                Defaults = limits.Defaults,
                DefaultZones = limits.Zones,
                // Einige Skalen hängen vom Geburtsjahr ab, deshalb rechnet die Seite sie nicht selbst aus.
                BmiLimits = Enum.GetValues<BmiScale>().Where(s => s != BmiScale.Custom)
                    .ToDictionary(s => s.ToString(), s => BodyMassIndex.LimitsFor(s, limits.CurrentYear - settings.BirthYear)),
                AgeScales = Enum.GetValues<BmiScale>().Where(BodyMassIndex.DependsOnAge),
                Metrics = limits.Metrics.Values.Select(m => new { m.Key, m.Label, m.Unit }),
            };
        });
        api.MapPut("", (Account account, ChartLimits limits, PersonalSettings request) =>
        {
            if (request.Limits is null || request.Limits.Keys.FirstOrDefault(key => !limits.Metrics.ContainsKey(key)) is not null)
            {
                return Results.BadRequest(new { error = "Diese Messreihe gibt es nicht." });
            }

            if (request.FindError(limits.CurrentYear) is { } error)
            {
                return Results.BadRequest(new { error });
            }

            // Was der Vorgabe gleicht, folgt ihr auch in Zukunft.
            account.Settings.Save(request with
            {
                HeartRateZones = request.HeartRateZones is { } zones && !zones.SequenceEqual(limits.Zones) ? zones : null,
                Limits = request.Limits
                    .Where(l => l.Value != (limits.Defaults.GetValueOrDefault(l.Key) ?? Limits.None))
                    .ToDictionary(),
            });
            return Results.NoContent();
        });
    }
}
