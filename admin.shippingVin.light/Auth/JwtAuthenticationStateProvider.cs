using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using shared.shippingVin.light.Auth;

namespace admin.shippingVin.light.Auth;

/// <summary>
/// État de connexion du back office, construit à partir du JWT de la session.
/// Un jeton d'accès expiré ne déconnecte pas : il est rafraîchi au prochain appel API ; seule l'expiration
/// (ou la révocation) du refresh token met fin à la session.
/// </summary>
public sealed class JwtAuthenticationStateProvider(SessionStore store, TimeProvider time) : AuthenticationStateProvider
{
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        var session = await store.GetAsync();
        if (session is null || session.RefreshTokenExpiresAt <= time.GetUtcNow().UtcDateTime)
        {
            return Anonymous;
        }

        return new AuthenticationState(JwtClaims.ToPrincipal(session.AccessToken));
    }

    public void NotifyChanged() => NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
}
