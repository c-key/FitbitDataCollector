using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;

namespace HealthDataCollector.Web;

/// <summary>
/// Schützt die Oberfläche: Passwort für Zugriffe aus dem Netz, Abwehr fremder Webseiten, Sicherheits-Header.
/// </summary>
internal static class AccessControl
{
    private const string LoginLimit = "login";

    public static void AddAccessControl(this IServiceCollection services, CollectorOptions options)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(cookie =>
        {
            cookie.Cookie.Name = "fdc-session";
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Lax;
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            cookie.ExpireTimeSpan = TimeSpan.FromDays(7);
            cookie.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            cookie.Events.OnValidatePrincipal = context =>
            {
                if (context.Principal is not { } user
                    || !context.HttpContext.RequestServices.GetRequiredService<AccountAccess>().IsCurrent(user))
                {
                    context.RejectPrincipal();
                }

                return Task.CompletedTask;
            };
        });

        services.AddAuthorization(authorization =>
        {
            if (options.Password.Length > 0)
            {
                authorization.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            }
        });

        services.AddRateLimiter(limiter =>
        {
            limiter.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Bewusst für alle zusammen: Hinter Docker sehen alle Adressen gleich aus, und ein Limit je Name ließe sich umgehen.
            limiter.AddPolicy(LoginLimit, _ => RateLimitPartition.GetFixedWindowLimiter(
                LoginLimit, _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5) }));
        });
    }

    public static void UseSecurityHeaders(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        var headers = context.Response.Headers;
        headers.ContentSecurityPolicy =
            "default-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        headers["Cross-Origin-Opener-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers.CacheControl = "no-store";
        return next(context);
    });

    /// <summary>Ohne Passwort beantwortet die Anwendung nur Anfragen, die über localhost ankommen.</summary>
    public static void UseLocalOnlyWithoutPassword(this IApplicationBuilder app, CollectorOptions options) => app.Use((context, next) =>
    {
        var address = context.Connection.LocalIpAddress;
        if (options.Password.Length > 0 || address is null || IPAddress.IsLoopback(address))
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return context.Response.WriteAsync("Zugriff aus dem Netz braucht ein Passwort (Collector:Password).");
    });

    /// <summary>Eine fremde Webseite im selben Browser darf keine Änderungen auslösen.</summary>
    public static void UseSameOriginForChanges(this IApplicationBuilder app) => app.Use((context, next) =>
    {
        var request = context.Request;
        if (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method) || IsSameOrigin(request))
        {
            return next(context);
        }

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    });

    public static void MapLogin(this IEndpointRouteBuilder app)
    {
        app.MapPost("/login", async (HttpContext context, LoginRequest login, AccountAccess access) =>
        {
            if (access.Authenticate(login.Name, login.Password) is not { } user)
            {
                return Results.Unauthorized();
            }

            await context.SignInAsync(user, new AuthenticationProperties { IsPersistent = true });
            return Results.NoContent();
        }).AllowAnonymous().RequireRateLimiting(LoginLimit);

        app.MapPost("/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync();
            return Results.NoContent();
        });
    }

    private static bool IsSameOrigin(HttpRequest request)
    {
        var fetchSite = request.Headers["Sec-Fetch-Site"].ToString();
        if (fetchSite.Length > 0)
        {
            return fetchSite is "same-origin" or "none";
        }

        // Werkzeuge wie curl senden keinen Origin-Header, Browser bei POST immer.
        var origin = request.Headers.Origin.ToString();
        return origin.Length == 0
            || (Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.Authority == request.Host.Value);
    }

    internal sealed record LoginRequest(string? Name, string? Password);
}
