using System.Security.Claims;
using HealthDataCollector.Sqlite;

namespace HealthDataCollector.Web;

/// <summary>Zustand der Datenbank eines Kontos mit Hinweisen, wann sich Aufräumen lohnt.</summary>
internal static class DatabaseEndpoints
{
    private const long Megabyte = 1024 * 1024;
    private static readonly string? Version = typeof(DatabaseEndpoints).Assembly.GetName().Version?.ToString(3);

    public static void MapDatabase(this IEndpointRouteBuilder app)
    {
        var api = app.MapGroup("/api/accounts/{accountId}/storage");
        api.MapGet("", (Account account) =>
        {
            var state = account.Maintenance.Inspect();
            var diskFree = account.FreeDiskBytes;
            return new { state.Bytes, state.UnusedBytes, state.Sessions, state.Metrics, DiskFreeBytes = diskFree, Version, Hints = Hints(state, diskFree) };
        });
        api.MapPost("/check", (Account account) => Exclusive(account, () =>
        {
            var check = account.Export.WithTemporaryFile(account.Maintenance.Check);
            return Results.Ok(new { check.Problem, check.Bytes, check.CompactBytes, Worthwhile = IsWorthwhile(check.Bytes - check.CompactBytes, check.Bytes) });
        }));
        api.MapPost("/compact", (Account account) => Exclusive(account, () =>
        {
            account.Maintenance.Compact();
            return Results.NoContent();
        }));
        api.MapGet("/backup", (Account account, ClaimsPrincipal user, AccountAccess access) => new
        {
            Enabled = account.Backup.IsEnabled,
            account.Backup.IntervalDays,
            account.Backup.Keep,
            // Pfade auf dem Rechner gehen nur den Verwalter etwas an.
            Directory = account.Backup.IsEnabled && access.IsAdmin(user) ? account.Backup.DirectoryPath : null,
            LastError = Reason(account.Backup.LastError, access.IsAdmin(user)),
            Copies = account.Backup.GetCopies(),
        });
        api.MapPost("/backup", (Account account, ClaimsPrincipal user, AccountAccess access) =>
        {
            if (!account.Backup.IsEnabled)
            {
                return Conflict("Es ist kein Ordner für Sicherungen eingestellt.");
            }

            try
            {
                account.Backup.Create();
                return Results.NoContent();
            }
            catch (BackupException exception)
            {
                return Conflict($"Die Sicherung ist gescheitert: {Reason(exception.Message, access.IsAdmin(user))}");
            }
        });
    }

    internal static IReadOnlyList<string> Hints(StorageState state, long? diskFree)
    {
        var hints = new List<string>();
        if (IsWorthwhile(state.UnusedBytes, state.Bytes))
        {
            hints.Add("Mindestens ein Fünftel der Datei ist leer. Aufräumen gibt den Platz frei.");
        }

        if (diskFree < RequiredSpace(state.Bytes))
        {
            hints.Add("Auf dem Laufwerk wird der Platz knapp. Prüfen, Aufräumen und Export brauchen vorübergehend das Doppelte der Dateigröße.");
        }

        return hints;
    }

    /// <summary>Unter 20 % oder 20 MB steht der Gewinn in keinem Verhältnis zum Neuschreiben der ganzen Datei.</summary>
    internal static bool IsWorthwhile(long freed, long bytes) => freed >= 20 * Megabyte && freed * 5 >= bytes;

    private static IResult Exclusive(Account account, Func<IResult> action)
    {
        if (account.CurrentStep is not null)
        {
            return Conflict("Gerade läuft ein Abruf. Bitte danach noch einmal versuchen.");
        }

        return account.FreeDiskBytes < RequiredSpace(account.Maintenance.Inspect().Bytes)
            ? Conflict("Auf dem Laufwerk ist zu wenig Platz frei. Nötig ist das Doppelte der Dateigröße.")
            : action();
    }

    /// <summary>Fehlermeldungen des Betriebssystems enthalten Pfade.</summary>
    private static string? Reason(string? error, bool isAdmin) => error is null || isAdmin ? error : "Den Grund sieht der Verwalter.";

    private static long RequiredSpace(long bytes) => bytes * 2;

    private static IResult Conflict(string error) => Results.Json(new { error }, statusCode: StatusCodes.Status409Conflict);
}
