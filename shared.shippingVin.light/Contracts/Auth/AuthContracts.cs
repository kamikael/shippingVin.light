using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Auth;

/// <summary>Inscription d'un client. Le compte est connecté directement (renvoie un <see cref="AuthResponse"/>).</summary>
/// <param name="PhoneNumber">Format libre (« 6 77 45 89 12 », « +237 677458912 ») : normalisé en E.164 par l'API.</param>
/// <param name="AcceptTerms">« Je certifie être majeur(e) et j'accepte les conditions d'utilisation » : doit valoir true.</param>
public sealed record RegisterRequest(
    string FullName,
    string PhoneNumber,
    string Email,
    DateOnly DateOfBirth,
    string Password,
    bool AcceptTerms);

/// <param name="Identifier">Téléphone ou e-mail.</param>
public sealed record LoginRequest(string Identifier, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record UpdateProfileRequest(string FullName);

/// <param name="CityId">Ville active (liste de l'écran 04).</param>
public sealed record SetCityRequest(Guid CityId);

/// <param name="CityId">Ville du client (écran 04) ; null tant qu'elle n'est pas choisie.</param>
/// <param name="AgeVerified">Badge « Âge vérifié » du Profil : au moins une commande remise après contrôle de la pièce.</param>
public sealed record UserProfileResponse(
    Guid Id,
    string FullName,
    string? Email,
    string? PhoneNumber,
    DateOnly? DateOfBirth,
    IReadOnlyList<UserRole> Roles,
    DateTime CreatedAt,
    Guid? CityId = null,
    string? CityName = null,
    bool AgeVerified = false);

/// <summary>Jetons renvoyés par l'inscription, la connexion et le rafraîchissement.</summary>
/// <param name="AccessToken">JWT courte durée, à envoyer dans l'en-tête Authorization: Bearer.</param>
/// <param name="RefreshToken">Jeton longue durée, à usage unique : chaque rafraîchissement en renvoie un nouveau.</param>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserProfileResponse User);
