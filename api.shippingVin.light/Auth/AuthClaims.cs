using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace api.shippingVin.light.Auth;

/// <summary>Noms des claims du JWT (non remappés : MapInboundClaims = false).</summary>
public static class AuthClaims
{
    public const string Role = "role";
    public const string Name = JwtRegisteredClaimNames.Name;
    public const string Subject = JwtRegisteredClaimNames.Sub;

    /// <summary>Id de l'utilisateur connecté (claim « sub »).</summary>
    public static Guid GetUserId(this ClaimsPrincipal principal) =>
        Guid.TryParse(principal.FindFirstValue(Subject), out var id)
            ? id
            : throw new InvalidOperationException("Claim « sub » absent ou invalide : endpoint appelé sans [Authorize] ?");

    /// <summary>Id de l'utilisateur s'il est connecté, sinon null (endpoints anonymes).</summary>
    public static Guid? GetUserIdOrNull(this ClaimsPrincipal principal) =>
        principal.Identity?.IsAuthenticated == true && Guid.TryParse(principal.FindFirstValue(Subject), out var id) ? id : null;
}
