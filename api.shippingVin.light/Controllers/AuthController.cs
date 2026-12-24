using shared.shippingVin.light.Validation;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

[ApiController]
[Produces("application/json")]
[Tags("Authentification")]
public sealed class AuthController(
    AppDbContext db,
    UserManager<AppUser> userManager,
    TokenService tokens,
    AccountService accounts,
    IOptions<PhoneOptions> phoneOptions) : ControllerBase
{
    private const string InvalidCredentials = "Identifiants incorrects.";

    /// <summary>Inscription d'un client (âge légal contrôlé), connecté directement.</summary>
    [HttpPost(ApiRoutes.Auth.Register)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = await accounts.CreateAsync(
            new NewAccount(request.FullName, request.Email, request.PhoneNumber, request.Password, request.DateOfBirth),
            AppRoles.Client,
            createLinkedData: null,
            cancellationToken);

        var response = await tokens.IssueAsync(user, cancellationToken);
        return CreatedAtAction(nameof(GetProfile), null, response);
    }

    /// <summary>Connexion par téléphone ou e-mail.</summary>
    [HttpPost(ApiRoutes.Auth.Login)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await FindByIdentifierAsync(request.Identifier.Trim(), cancellationToken)
            ?? throw ApiException.Unauthorized(InvalidCredentials, "invalid_credentials");

        if (await userManager.IsLockedOutAsync(user))
        {
            throw ApiException.Forbidden(
                "Compte bloqué (trop d'essais ou compte suspendu). Réessayez plus tard ou contactez le support.",
                "account_locked");
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password))
        {
            await userManager.AccessFailedAsync(user);
            throw ApiException.Unauthorized(InvalidCredentials, "invalid_credentials");
        }

        await userManager.ResetAccessFailedCountAsync(user);
        return await tokens.IssueAsync(user, cancellationToken);
    }

    /// <summary>Échange un refresh token contre une nouvelle paire de jetons (l'ancien devient inutilisable).</summary>
    [HttpPost(ApiRoutes.Auth.Refresh)]
    [AllowAnonymous]
    [ProducesResponseType<AuthResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public Task<AuthResponse> Refresh(RefreshTokenRequest request, CancellationToken cancellationToken) =>
        tokens.RefreshAsync(request.RefreshToken, cancellationToken);

    /// <summary>Déconnexion : révoque le refresh token de cet appareil.</summary>
    [HttpPost(ApiRoutes.Auth.Logout)]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Logout(LogoutRequest request, CancellationToken cancellationToken)
    {
        await tokens.RevokeAsync(request.RefreshToken, cancellationToken);
        return NoContent();
    }

    /// <summary>Profil de l'utilisateur connecté.</summary>
    [HttpGet(ApiRoutes.Auth.Me)]
    [Authorize]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<UserProfileResponse> GetProfile()
    {
        var user = await GetCurrentUserAsync();
        await db.LoadCityAsync(user);
        return user.ToProfile(await userManager.GetRolesAsync(user));
    }

    /// <summary>Mise à jour du profil de l'utilisateur connecté.</summary>
    [HttpPut(ApiRoutes.Auth.Me)]
    [Authorize]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<UserProfileResponse> UpdateProfile(UpdateProfileRequest request)
    {
        var user = await GetCurrentUserAsync();
        user.FullName = request.FullName.Trim();
        AccountService.ThrowIfFailed(await userManager.UpdateAsync(user));

        await db.LoadCityAsync(user);
        return user.ToProfile(await userManager.GetRolesAsync(user));
    }

    /// <summary>Ville du compte (écran 04, puis Profil). Seule une ville active peut être choisie.</summary>
    [HttpPut(ApiRoutes.Auth.MyCity)]
    [Authorize]
    [ProducesResponseType<UserProfileResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<UserProfileResponse> SetCity(SetCityRequest request, CancellationToken cancellationToken)
    {
        var city = await db.Cities.SingleOrDefaultAsync(c => c.Id == request.CityId && c.Status == CityStatus.Active, cancellationToken)
            ?? throw ApiException.BadRequest("Cette ville n'est pas encore desservie. Choisissez une autre ville.", "city_unavailable");

        var user = await GetCurrentUserAsync();
        user.CityId = city.Id;
        user.City = city;
        AccountService.ThrowIfFailed(await userManager.UpdateAsync(user));

        return user.ToProfile(await userManager.GetRolesAsync(user));
    }

    private async Task<AppUser?> FindByIdentifierAsync(string identifier, CancellationToken cancellationToken)
    {
        if (identifier.Contains('@'))
        {
            return await userManager.FindByEmailAsync(identifier);
        }

        return PhoneNumbers.TryNormalize(identifier, phoneOptions.Value.DefaultCountryCode, out var phone)
            ? await db.Users.SingleOrDefaultAsync(u => u.PhoneNumber == phone, cancellationToken)
            : null;
    }

    private async Task<AppUser> GetCurrentUserAsync() =>
        await userManager.FindByIdAsync(User.GetUserId().ToString())
        ?? throw ApiException.Unauthorized("Compte introuvable. Reconnectez-vous.", "user_not_found");
}
