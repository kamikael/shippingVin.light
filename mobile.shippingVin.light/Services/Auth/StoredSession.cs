using System.Text.Json.Serialization;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.Services.Auth;

/// <summary>Session de l'utilisateur, gardée dans le stockage sécurisé de l'appareil (Keychain / Keystore).</summary>
public sealed record StoredSession(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserProfileResponse User)
{
    public static StoredSession From(AuthResponse response) => new(
        response.AccessToken,
        response.AccessTokenExpiresAt,
        response.RefreshToken,
        response.RefreshTokenExpiresAt,
        response.User);
}

/// <summary>Sérialisation générée à la compilation (compatible trimming).</summary>
[JsonSourceGenerationOptions(System.Text.Json.JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(StoredSession))]
[JsonSerializable(typeof(List<mobile.shippingVin.light.Services.Driver.PendingMissionOutcome>))]
internal sealed partial class MobileJsonContext : JsonSerializerContext;
