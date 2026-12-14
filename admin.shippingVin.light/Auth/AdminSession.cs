using shared.shippingVin.light.Contracts.Auth;

namespace admin.shippingVin.light.Auth;

/// <summary>Session de l'admin conservée dans le navigateur (ProtectedLocalStorage : chiffrée, illisible côté client).</summary>
public sealed record AdminSession(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt)
{
    public static AdminSession From(AuthResponse response) => new(
        response.AccessToken,
        response.AccessTokenExpiresAt,
        response.RefreshToken,
        response.RefreshTokenExpiresAt);
}

/// <summary>Pourquoi l'admin se retrouve sur la page de connexion (message affiché).</summary>
public enum SignOutReason
{
    None,
    SignedOut,
    Expired,
    Forbidden,
}
