using System.Net;
using admin.shippingVin.light.Api;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;

namespace admin.shippingVin.light.Auth;

public enum LoginOutcome
{
    Success,
    NotAdmin,
}

/// <summary>
/// Connexion, rafraîchissement du jeton et déconnexion de l'admin (un service par circuit = par onglet).
/// </summary>
public sealed class AdminAuthService(
    ApiHttp http,
    SessionStore store,
    JwtAuthenticationStateProvider authState,
    TimeProvider time,
    ILogger<AdminAuthService> logger)
{
    /// <summary>Rafraîchir un peu avant l'expiration, pour qu'un appel ne parte jamais avec un jeton périmé.</summary>
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(1);

    private readonly IAuthApi _anonymous = http.CreateAnonymous<IAuthApi>();

    // Un refresh token ne sert qu'une fois (l'API révoque toute la session en cas de réutilisation) :
    // deux appels simultanés ne doivent jamais rafraîchir en parallèle.
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    /// <summary>Raison de la dernière fin de session, affichée par la page de connexion.</summary>
    public SignOutReason LastSignOutReason { get; private set; }

    /// <summary>Lève une ApiException (401 identifiants invalides, 429…) que la page de connexion affiche.</summary>
    public async Task<LoginOutcome> LoginAsync(string identifier, string password, CancellationToken cancellationToken = default)
    {
        var response = await _anonymous.LoginAsync(new LoginRequest(identifier, password), cancellationToken);
        if (!IsAdmin(response))
        {
            await RevokeQuietlyAsync(response.RefreshToken);
            return LoginOutcome.NotAdmin;
        }

        await store.SaveAsync(AdminSession.From(response));
        LastSignOutReason = SignOutReason.None;
        authState.NotifyChanged();
        return LoginOutcome.Success;
    }

    public async Task LogoutAsync(SignOutReason reason = SignOutReason.SignedOut)
    {
        if (await store.GetAsync() is { } session)
        {
            await RevokeQuietlyAsync(session.RefreshToken);
        }

        await EndSessionAsync(reason);
    }

    /// <summary>Jeton d'accès valide, rafraîchi si besoin ; null si l'admin n'est pas (ou plus) connecté.</summary>
    public async Task<string?> GetAccessTokenAsync(CancellationToken cancellationToken = default)
    {
        var session = await store.GetAsync();
        if (session is null || !NeedsRefresh(session))
        {
            return session?.AccessToken;
        }

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            // Un autre appel a peut-être rafraîchi pendant l'attente.
            session = await store.GetAsync();
            if (session is null || !NeedsRefresh(session))
            {
                return session?.AccessToken;
            }

            if (session.RefreshTokenExpiresAt <= Now)
            {
                await EndSessionAsync(SignOutReason.Expired);
                return null;
            }

            AuthResponse response;
            try
            {
                response = await _anonymous.RefreshAsync(new RefreshTokenRequest(session.RefreshToken), cancellationToken);
            }
            catch (ApiException ex) when (ex.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
            {
                // Refresh token expiré ou révoqué : fin de session. (Une panne réseau, elle, remonte à l'appelant.)
                logger.LogInformation("Rafraîchissement refusé ({Status}) : fin de session admin.", ex.StatusCode);
                await EndSessionAsync(SignOutReason.Expired);
                return null;
            }

            if (!IsAdmin(response))
            {
                await RevokeQuietlyAsync(response.RefreshToken);
                await EndSessionAsync(SignOutReason.Forbidden);
                return null;
            }

            await store.SaveAsync(AdminSession.From(response));
            authState.NotifyChanged();
            return response.AccessToken;
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    /// <summary>Compte connecté mais sans le rôle Admin : on le déconnecte.</summary>
    public Task RejectNonAdminAsync() => LogoutAsync(SignOutReason.Forbidden);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private bool NeedsRefresh(AdminSession session) => session.AccessTokenExpiresAt - RefreshMargin <= Now;

    private static bool IsAdmin(AuthResponse response) => response.User.Roles.Contains(UserRole.Admin);

    private async Task EndSessionAsync(SignOutReason reason)
    {
        LastSignOutReason = reason;
        await store.ClearAsync();
        authState.NotifyChanged();
    }

    private async Task RevokeQuietlyAsync(string refreshToken)
    {
        try
        {
            await _anonymous.LogoutAsync(new LogoutRequest(refreshToken));
        }
        catch (Exception ex) when (ex is ApiException or ApiRequestException or HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Révocation du refresh token impossible (session supprimée localement quand même).");
        }
    }
}
