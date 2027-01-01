using System.Buffers.Text;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using HealthDataCollector.Core.Ports;
using HealthDataCollector.Http;
using static HealthDataCollector.Http.JsonValues;

namespace HealthDataCollector.Garmin;

public sealed record GarminToken(string AccessToken, DateTimeOffset ExpiresAt)
{
    /// <summary>Verhindert, dass Tokens über ToString in Protokolle geraten.</summary>
    public override string ToString() => $"GarminToken (gültig bis {ExpiresAt:O})";
}

/// <summary>Tauscht den persönlichen API-Schlüssel gegen ein Access-Token.</summary>
public sealed class GarminLoginClient(HttpClient http, TimeProvider time)
{
    internal const string Host = "https://personal.connectapi.garmin.com";
    private const int DaysToSearch = 7;

    /// <exception cref="ReauthorizationRequiredException">Garmin kennt den Schlüssel nicht oder er ist abgelaufen.</exception>
    public async Task<GarminToken> ExchangeAsync(string apiKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Host}/personalapitoken-service/personal-api/personal-api-key/token");
        request.Headers.TryAddWithoutValidation("Authorization", $"ApiKey {apiKey}");
        request.Headers.TryAddWithoutValidation("Accept", "*/*");
        using var response = await http.SendAsync(request, cancellationToken);
        var isJson = response.Content.Headers.ContentType?.MediaType?.EndsWith("json", StringComparison.OrdinalIgnoreCase) == true;
        if (response.StatusCode == HttpStatusCode.Unauthorized || (response.StatusCode == HttpStatusCode.Forbidden && isJson))
        {
            throw new ReauthorizationRequiredException("Garmin hat den API-Schlüssel abgelehnt oder er ist abgelaufen.");
        }

        RetryAfter.ThrowIfLimited(response, time);

        // Alles andere, auch 403 mit einer HTML-Seite, kommt von Störungen oder dem Schutz vor Überlast und beendet den Lauf.
        response.EnsureSuccessStatusCode();

        // Der Inhalt ist das Token selbst, ohne JSON darum.
        var token = (await response.Content.ReadAsStringAsync(cancellationToken)).Trim();
        return token.Length > 0 && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_')
            ? new GarminToken(token, ReadExpiry(token) ?? time.GetUtcNow().AddHours(1))
            : throw new HealthSourceException("Die Antwort enthält kein Token.");
    }

    /// <summary>Kennung der Person, unabhängig vom änderbaren Anzeigenamen.</summary>
    public async Task<string> GetUserIdAsync(GarminToken token, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(token);

        // Für Tage ohne Daten kann die Antwort leer sein, dann hilft ein früherer Tag.
        for (var daysAgo = 0; daysAgo < DaysToSearch; daysAgo++)
        {
            if (await FindUserIdAsync(token, time.GetLocalNow().AddDays(-daysAgo), cancellationToken) is { } id)
            {
                return id;
            }
        }

        throw new HealthSourceException($"Garmin nennt in den letzten {DaysToSearch} Tagen keine Kennung.");
    }

    private async Task<string?> FindUserIdAsync(GarminToken token, DateTimeOffset day, CancellationToken cancellationToken)
    {
        var date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{Host}/usersummary-service/usersummary/daily?calendarDate={date}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.AccessToken);
        using var response = await http.SendAsync(request, cancellationToken);
        RetryAfter.ThrowIfLimited(response, time);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength == 0)
        {
            return null;
        }

        using var json = await HealthApiClient.ReadJsonAsync(response, cancellationToken);
        return Number(json.RootElement, "userProfileId")?.ToString("F0", CultureInfo.InvariantCulture);
    }

    /// <summary>Die Antwort nennt keine Laufzeit, sie steht nur im Token selbst.</summary>
    private static DateTimeOffset? ReadExpiry(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3 || !Base64Url.IsValid(parts[1]))
        {
            return null;
        }

        try
        {
            using var claims = JsonDocument.Parse(Base64Url.DecodeFromChars(parts[1]));
            return Number(claims.RootElement, "exp") is { } seconds ? DateTimeOffset.FromUnixTimeSeconds((long)seconds) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
