using Microsoft.Extensions.Logging;
using System.Net;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;
using mobile.shippingVin.light.Services.Api;

namespace mobile.shippingVin.light.Services.Auth;

/// <summary>
/// Session de l'utilisateur connecté : jetons, rafraîchissement, déconnexion.
/// Le jeton d'accès est rafraîchi un peu avant son expiration, et aussi quand l'API répond 401 (AuthHeaderHandler).
/// </summary>
public sealed class AuthSession(ApiHttpClients clients, SessionStore store, TimeProvider time, ILogger<AuthSession> logger)
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);

    private readonly IAuthApi _anonymous = clients.CreateAnonymous<IAuthApi>();

    // Un refresh token ne sert qu'une fois (l'API révoque la session en cas de réutilisation) :
    // jamais deux rafraîchissements en parallèle.
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    /// <summary>Session terminée sans action de l'utilisateur (refresh token expiré ou révoqué) : retour à la connexion.</summary>
    public event EventHandler? SessionExpired;

    public async Task<UserProfileResponse?> GetUserAsync() => (await store.GetAsync())?.User;

    public async Task<bool> IsSignedInAsync() =>
        await store.GetAsync() is { } session && session.RefreshTokenExpiresAt > Now;

    /// <summary>
    /// Rôles de l'utilisateur connecté, lus dans le JWT (source de vérité de l'API) ; à défaut, ceux du profil enregistré.
    /// Le JWT peut être expiré : il ne sert ici qu'à choisir l'espace, l'API revérifie à chaque appel.
    /// </summary>
    public async Task<IReadOnlyList<UserRole>> GetRolesAsync()
    {
        if (await store.GetAsync() is not { } session)
        {
            return [];
        }

        var roles = JwtClaims.Roles(session.AccessToken);
        return roles.Count > 0 ? roles : session.User.Roles;
    }

    /// <summary>Met à jour le profil gardé avec la session (ex. ville choisie), sans toucher aux jetons.</summary>
    public async Task UpdateUserAsync(UserProfileResponse user)
    {
        if (await store.GetAsync() is { } session)
        {
            await store.SaveAsync(session with { User = user });
        }
    }

    /// <summary>À appeler après une connexion ou une inscription réussie.</summary>
    public Task SignInAsync(AuthResponse response) => store.SaveAsync(StoredSession.From(response));

    public async Task SignOutAsync()
    {
        if (await store.GetAsync() is { } session)
        {
            try
            {
                await _anonymous.LogoutAsync(new LogoutRequest(session.RefreshToken));
            }
            catch (Exception ex) when (ex is ApiException or ApiRequestException or HttpRequestException or TaskCanceledException)
            {
                logger.LogWarning(ex, "Révocation impossible (hors ligne ?) : session supprimée localement.");
            }
        }

        await store.ClearAsync();
    }

    /// <summary>Jeton d'accès valide (rafraîchi si besoin), ou null si personne n'est connecté.</summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        var session = await store.GetAsync();
        if (session is null || session.AccessTokenExpiresAt - RefreshMargin > Now)
        {
            return session?.AccessToken;
        }

        return await RefreshAsync(rejectedToken: session.AccessToken, cancellationToken);
    }

    /// <summary>
    /// L'API a refusé <paramref name="rejectedToken"/> (401) : rafraîchit, sauf si un autre appel l'a déjà fait.
    /// Renvoie le nouveau jeton, ou null si la session est terminée.
    /// </summary>
    public async Task<string?> RefreshAsync(string rejectedToken, CancellationToken cancellationToken)
    {
        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            var session = await store.GetAsync();
            if (session is null)
            {
                return null;
            }

            if (session.AccessToken != rejectedToken)
            {
                return session.AccessToken; // déjà rafraîchi par un appel parallèle
            }

            if (session.RefreshTokenExpiresAt <= Now)
            {
                await EndSessionAsync();
                return null;
            }

            try
            {
                var response = await _anonymous.RefreshAsync(new RefreshTokenRequest(session.RefreshToken), cancellationToken);
                await store.SaveAsync(StoredSession.From(response));
                return response.AccessToken;
            }
            catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
            {
                // Refresh token expiré ou révoqué. (Une panne réseau, elle, remonte à l'appelant : la session reste.)
                logger.LogInformation("Rafraîchissement refusé ({Status}) : fin de session.", ex.StatusCode);
                await EndSessionAsync();
                return null;
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private async Task EndSessionAsync()
    {
        await store.ClearAsync();
        SessionExpired?.Invoke(this, EventArgs.Empty);
    }
}
