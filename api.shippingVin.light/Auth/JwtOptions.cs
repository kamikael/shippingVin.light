namespace api.shippingVin.light.Auth;

/// <summary>Section « Jwt ». SigningKey est un secret : user-secrets en local, variable d'environnement Jwt__SigningKey ailleurs.</summary>
public class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "boitexpress-api";
    public string Audience { get; set; } = "boitexpress-clients";

    /// <summary>Clé HMAC-SHA256, au moins 32 octets.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenMinutes { get; set; } = 15;
    /// <summary>
    /// Durée d'une session sans ouvrir l'app : elle repart à chaque rafraîchissement (toutes les 15 min d'usage). Connecté
    /// une fois, l'utilisateur ne se reconnecte que s'il se déconnecte ou n'ouvre pas l'app pendant un an.
    /// </summary>
    public int RefreshTokenDays { get; set; } = 365;
}
