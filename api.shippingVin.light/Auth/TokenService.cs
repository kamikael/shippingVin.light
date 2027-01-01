using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using shared.shippingVin.light.Contracts.Auth;

namespace api.shippingVin.light.Auth;

/// <summary>
/// Émet les jetons d'accès (JWT) et gère les refresh tokens :
/// rotation à chaque usage (la durée repart à chaque fois : connecté une fois, l'utilisateur le reste tant qu'il ouvre
/// l'app au moins une fois par <see cref="JwtOptions.RefreshTokenDays"/>), et détection de réutilisation (un jeton déjà
/// tourné qui revient = vol probable → toutes les sessions de l'utilisateur sont révoquées). Exception : si le jeton
/// suivant n'a jamais servi, l'app n'a pas reçu la réponse (réseau coupé) ; on lui en donne un nouveau au lieu de la
/// déconnecter.
/// </summary>
public sealed class TokenService(
    AppDbContext db,
    UserManager<AppUser> userManager,
    IOptions<JwtOptions> jwtOptions,
    TimeProvider time)
{
    private const string InvalidRefreshCode = "invalid_refresh_token";
    private const string InvalidRefreshMessage = "Votre session a expiré. Reconnectez-vous.";

    private readonly JwtOptions _jwt = jwtOptions.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public async Task<AuthResponse> IssueAsync(AppUser user, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var refresh = NewRefreshToken(user.Id, now, out var rawRefresh);
        db.RefreshTokens.Add(refresh);
        await db.SaveChangesAsync(cancellationToken);

        return await BuildResponseAsync(user, rawRefresh, refresh, now);
    }

    public async Task<AuthResponse> RefreshAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var hash = Hash(rawRefreshToken);

        var current = await db.RefreshTokens
            .AsNoTracking()
            .Include(t => t.User)
            .SingleOrDefaultAsync(t => t.TokenHash == hash, cancellationToken)
            ?? throw ApiException.Unauthorized(InvalidRefreshMessage, InvalidRefreshCode);

        if (current.RevokedAt is not null)
        {
            if (current.ReplacedByTokenId is { } replacedBy && await ReissueAfterLostResponseAsync(current, replacedBy, now, cancellationToken) is { } again)
            {
                return again;
            }

            // Jeton déjà utilisé ou révoqué qui revient : on coupe toutes les sessions.
            await RevokeAllAsync(current.UserId, cancellationToken);
            throw ApiException.Unauthorized(InvalidRefreshMessage, InvalidRefreshCode);
        }

        if (current.ExpiresAt <= now)
        {
            throw ApiException.Unauthorized(InvalidRefreshMessage, InvalidRefreshCode);
        }

        var user = current.User;
        if (await userManager.IsLockedOutAsync(user))
        {
            await RevokeAllAsync(user.Id, cancellationToken);
            throw ApiException.Forbidden("Votre compte est bloqué. Contactez le support.", "account_locked");
        }

        var next = NewRefreshToken(user.Id, now, out var rawNext);

        // Révocation conditionnelle : si deux requêtes tournent le même jeton en même temps, une seule gagne.
        var revoked = await db.RefreshTokens
            .Where(t => t.Id == current.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenId, next.Id)
                .SetProperty(t => t.UpdatedAt, now), cancellationToken);

        if (revoked == 0)
        {
            throw ApiException.Unauthorized(InvalidRefreshMessage, InvalidRefreshCode);
        }

        db.RefreshTokens.Add(next);
        await db.SaveChangesAsync(cancellationToken);

        return await BuildResponseAsync(user, rawNext, next, now);
    }

    /// <summary>
    /// Jeton déjà tourné qui revient alors que son remplaçant n'a jamais servi : la réponse du rafraîchissement précédent
    /// s'est perdue (réseau coupé) et l'app a gardé l'ancien. On révoque ce remplaçant jamais reçu et on en émet un
    /// nouveau ; null si le remplaçant a déjà servi (réutilisation réelle) ou n'est plus valable.
    /// </summary>
    private async Task<AuthResponse?> ReissueAfterLostResponseAsync(RefreshToken current, Guid replacedBy, DateTime now, CancellationToken cancellationToken)
    {
        if (current.ExpiresAt <= now || await userManager.IsLockedOutAsync(current.User))
        {
            return null;
        }

        var next = NewRefreshToken(current.UserId, now, out var rawNext);

        // Conditionnel : si le remplaçant sert entre-temps (ou si deux renvois se croisent), un seul gagne.
        var unused = await db.RefreshTokens
            .Where(t => t.Id == replacedBy && t.RevokedAt == null && t.ExpiresAt > now)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.ReplacedByTokenId, next.Id)
                .SetProperty(t => t.UpdatedAt, now), cancellationToken);
        if (unused == 0)
        {
            return null;
        }

        await db.RefreshTokens
            .Where(t => t.Id == current.Id)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.ReplacedByTokenId, next.Id)
                .SetProperty(t => t.UpdatedAt, now), cancellationToken);
        db.RefreshTokens.Add(next);
        await db.SaveChangesAsync(cancellationToken);

        return await BuildResponseAsync(current.User, rawNext, next, now);
    }

    /// <summary>Déconnexion : révoque ce refresh token. Sans effet s'il est inconnu ou déjà révoqué.</summary>
    public async Task RevokeAsync(string rawRefreshToken, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var hash = Hash(rawRefreshToken);

        await db.RefreshTokens
            .Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.UpdatedAt, now), cancellationToken);
    }

    /// <summary>Révoque toutes les sessions d'un utilisateur (vol de jeton, suspension du compte).</summary>
    public async Task RevokeAllAsync(Guid userId, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;

        await db.RefreshTokens
            .Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.RevokedAt, now)
                .SetProperty(t => t.UpdatedAt, now), cancellationToken);
    }

    private async Task<AuthResponse> BuildResponseAsync(AppUser user, string rawRefresh, RefreshToken refresh, DateTime now)
    {
        var roles = await userManager.GetRolesAsync(user);
        var profile = await db.ProfileAsync(user, roles);
        var accessExpiresAt = now.AddMinutes(_jwt.AccessTokenMinutes);
        var accessToken = CreateAccessToken(user, roles, now, accessExpiresAt);

        return new AuthResponse(accessToken, accessExpiresAt, rawRefresh, refresh.ExpiresAt, profile);
    }

    private string CreateAccessToken(AppUser user, IEnumerable<string> roles, DateTime now, DateTime expiresAt)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
            new(JwtRegisteredClaimNames.Name, user.FullName)
        };

        if (user.Email is not null)
        {
            claims.Add(new Claim(JwtRegisteredClaimNames.Email, user.Email));
        }

        claims.AddRange(roles.Select(role => new Claim(AuthClaims.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));

        return _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            Subject = new ClaimsIdentity(claims),
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        });
    }

    private RefreshToken NewRefreshToken(Guid userId, DateTime now, out string rawToken)
    {
        rawToken = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

        return new RefreshToken
        {
            UserId = userId,
            TokenHash = Hash(rawToken),
            ExpiresAt = now.AddDays(_jwt.RefreshTokenDays)
        };
    }

    private static string Hash(string rawToken) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));
}
