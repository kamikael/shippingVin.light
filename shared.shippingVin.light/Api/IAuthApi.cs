using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;

namespace shared.shippingVin.light.Api;

/// <summary>
/// Client Refit de l'authentification (mobile et admin).
/// Les méthodes marquées [Headers("Authorization: Bearer")] attendent un AuthorizationHeaderValueGetter
/// configuré dans RefitSettings pour fournir le jeton d'accès.
/// </summary>
public interface IAuthApi
{
    [Post("/" + ApiRoutes.Auth.Register)]
    Task<AuthResponse> RegisterAsync([Body] RegisterRequest request, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Auth.Login)]
    Task<AuthResponse> LoginAsync([Body] LoginRequest request, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Auth.Refresh)]
    Task<AuthResponse> RefreshAsync([Body] RefreshTokenRequest request, CancellationToken cancellationToken = default);

    /// <summary>Révoque le refresh token. Pas besoin d'un jeton d'accès valide : le refresh token suffit.</summary>
    [Post("/" + ApiRoutes.Auth.Logout)]
    Task LogoutAsync([Body] LogoutRequest request, CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Auth.Me)]
    [Headers("Authorization: Bearer")]
    Task<UserProfileResponse> GetProfileAsync(CancellationToken cancellationToken = default);

    /// <summary>Ville du compte (écran 04 et Profil) ; ville active uniquement.</summary>
    [Put("/" + ApiRoutes.Auth.MyCity)]
    [Headers("Authorization: Bearer")]
    Task<UserProfileResponse> SetCityAsync([Body] SetCityRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.Auth.Me)]
    [Headers("Authorization: Bearer")]
    Task<UserProfileResponse> UpdateProfileAsync([Body] UpdateProfileRequest request, CancellationToken cancellationToken = default);
}
