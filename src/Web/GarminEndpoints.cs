using HealthDataCollector.Core.Ports;
using HealthDataCollector.Garmin;

namespace HealthDataCollector.Web;

/// <summary>Verbindet ein Konto über den persönlichen API-Schlüssel mit Garmin.</summary>
internal static partial class GarminEndpoints
{
    private const int MaxKeyLength = 4000;

    public static void MapGarmin(this IEndpointRouteBuilder app) => app.MapPost("/api/accounts/{accountId}/garmin-key", ConnectAsync);

    private static async Task<IResult> ConnectAsync(
        Account account,
        ApiKey request,
        GarminLoginClient login,
        AccountRegistry accounts,
        ILogger<GarminLoginClient> logger,
        CancellationToken cancellationToken)
    {
        var key = request.Key?.Trim() ?? "";
        if (account.Connection is not GarminTokenProvider tokens || key.Length is 0 or > MaxKeyLength || !key.All(char.IsAscii) || key.Any(char.IsControl))
        {
            return Refuse("Der Schlüssel ist leer oder enthält unerlaubte Zeichen.");
        }

        var step = "Schlüssel tauschen";
        try
        {
            var token = await login.ExchangeAsync(key, cancellationToken);
            step = "Kennung abfragen";
            var userId = await login.GetUserIdAsync(token, cancellationToken);
            if (account.SourceUserId is { } known && known != userId)
            {
                return Refuse("Der Schlüssel gehört zu einem anderen Garmin-Konto als bisher. Lege dafür ein eigenes Konto an, sonst vermischen sich die Daten.");
            }

            if (accounts.IsTaken(account, userId))
            {
                return Refuse("Dieses Garmin-Konto ist schon mit einem anderen Konto verbunden.");
            }

            account.Connect(userId, () => tokens.Accept(key, token));
            return Results.NoContent();
        }
        catch (ReauthorizationRequiredException)
        {
            return Refuse("Garmin hat den Schlüssel abgelehnt. Er ist falsch, abgelaufen oder gelöscht.");
        }
        catch (Exception exception) when (ConnectFailure.Describe(exception, cancellationToken) is { } reason)
        {
            LogConnectFailure(logger, account.Id, step, reason);
            return Results.Json(new { error = $"Garmin hat nicht wie erwartet geantwortet. {step}: {reason}" }, statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static IResult Refuse(string error) => Results.BadRequest(new { error });

    [LoggerMessage(LogLevel.Warning, "Konto {Account}: Verbinden mit Garmin gescheitert ({Step}: {Reason})")]
    private static partial void LogConnectFailure(ILogger logger, string account, string step, string reason);

    internal sealed record ApiKey(string? Key)
    {
        public override string ToString() => nameof(ApiKey);
    }
}
