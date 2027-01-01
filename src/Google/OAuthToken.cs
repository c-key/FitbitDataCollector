namespace HealthDataCollector.Google;

public sealed record OAuthToken(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt, IReadOnlyList<string> Scopes)
{
    /// <summary>Verhindert, dass Tokens über ToString in Protokolle geraten.</summary>
    public override string ToString() => $"OAuthToken (gültig bis {ExpiresAt:O})";
}

/// <summary>Verschlüsselte Ablage des Tokens, umgesetzt im Host.</summary>
public interface ITokenStore
{
    OAuthToken? Load();

    void Save(OAuthToken token);

    void Delete();
}

public sealed class GoogleOptions
{
    public string ClientId { get; set; } = "";

    public string ClientSecret { get; set; } = "";

    /// <summary>Berechtigungen, die nicht angefragt werden, z. B. „nutrition.readonly“. Google lehnt sonst die ganze Anmeldung ab.</summary>
    public IReadOnlyList<string> ExcludedScopes { get; set; } = [];

    public bool IsConfigured => ClientId.Length > 0 && ClientSecret.Length > 0;

    internal bool IsExcluded(string scope) => ExcludedScopes.Any(e => scope.EndsWith($".{e}", StringComparison.Ordinal) || scope == e);
}
