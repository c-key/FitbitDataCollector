using System.Security.Claims;
using HealthDataCollector.Google;
using Microsoft.AspNetCore.Authentication;

namespace HealthDataCollector.Web;

/// <summary>Konten anlegen, umbenennen, löschen und ihre Zugänge verwalten.</summary>
internal static class AccountEndpoints
{
    private const string InvalidName = "Der Name ist leer, zu lang oder schon vergeben.";

    public static void MapAccounts(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/accounts", (ClaimsPrincipal user, AccountAccess access, CollectorOptions options, GoogleOptions google) => new
        {
            options.Demo,
            HasPassword = options.Password.Length > 0,
            IsAdmin = access.IsAdmin(user),
            Configured = options.Demo || google.IsConfigured,
            Accounts = access.Visible(user).Select(a => new { a.Id, a.Name, Source = a.Kind, HasAccess = a.PasswordHash is not null }),
        });
        app.MapPost("/api/accounts", (NewAccount request, AccountRegistry accounts) =>
            accounts.TryAdd(request.Name, request.Source, out var account)
                ? Results.Ok(new { account.Id, account.Name })
                : BadRequest(InvalidName)).AddEndpointFilter(ManageAsync);

        var api = app.MapGroup("/api/accounts/{accountId}");
        api.MapPut("", (Account account, NewName request, AccountRegistry accounts) =>
            accounts.TryRename(account, request.Name) ? Results.NoContent() : BadRequest(InvalidName)).AddEndpointFilter(ManageAsync);
        api.MapPost("/delete", DeleteAsync).AddEndpointFilter(ManageAsync);
        api.MapPost("/password", SetPasswordAsync);
        api.MapDelete("/password", (Account account, ClaimsPrincipal user, AccountAccess access) =>
        {
            if (!access.IsAdmin(user))
            {
                return Forbidden();
            }

            account.SetPasswordHash(null);
            return Results.NoContent();
        });
    }

    /// <summary>Konten verwaltet nur der Verwalter. Die erfundenen Konten der Demo stehen fest.</summary>
    private static async ValueTask<object?> ManageAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        if (!services.GetRequiredService<AccountAccess>().IsAdmin(context.HttpContext.User))
        {
            return Forbidden();
        }

        return services.GetRequiredService<CollectorOptions>().Demo ? BadRequest("In der Demo stehen die Konten fest.") : await next(context);
    }

    /// <summary>Der Name als Bestätigung schützt vor einem Klick im falschen Konto.</summary>
    private static async Task<IResult> DeleteAsync(Account account, Deletion request, AccountRegistry accounts)
    {
        if (request.Name != account.Name)
        {
            return BadRequest("Der Name stimmt nicht mit dem Konto überein. Gelöscht ist nichts.");
        }

        return await accounts.DeleteAsync(account, request.WithBackups) is { } deleted
            ? Results.Ok(deleted)
            : BadRequest("Dieses Konto ist schon gelöscht.");
    }

    /// <summary>Der Verwalter setzt das Passwort jedes Kontos, ein Kontozugang nur das eigene.</summary>
    private static async Task<IResult> SetPasswordAsync(Account account, NewPassword request, HttpContext context, AccountAccess access)
    {
        if (!AccountAccess.IsAcceptable(request.Password))
        {
            return BadRequest($"Das Passwort braucht mindestens {AccountAccess.MinPasswordLength} Zeichen.");
        }

        var hash = AccountAccess.Hash(request.Password!);
        account.SetPasswordHash(hash);
        if (!access.IsAdmin(context.User))
        {
            await context.SignInAsync(AccountAccess.CreateUser(account.Id, hash), new AuthenticationProperties { IsPersistent = true });
        }

        return Results.NoContent();
    }

    private static IResult BadRequest(string error) => Results.BadRequest(new { error });

    private static IResult Forbidden() =>
        Results.Json(new { error = "Das darf nur der Verwalter." }, statusCode: StatusCodes.Status403Forbidden);

    internal sealed record NewAccount(string? Name, SourceKind Source = SourceKind.Google);

    internal sealed record NewName(string? Name);

    /// <param name="Name">Der Kontoname, zur Bestätigung eingetippt.</param>
    internal sealed record Deletion(string? Name, bool WithBackups = false);

    internal sealed record NewPassword(string? Password);
}
