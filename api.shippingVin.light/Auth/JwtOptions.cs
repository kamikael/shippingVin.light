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
    public int RefreshTokenDays { get; set; } = 30;
}
