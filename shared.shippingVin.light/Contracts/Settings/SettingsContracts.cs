using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Settings;

/// <summary>Paramètres de la plateforme (écran A6).</summary>
/// <param name="CommissionPercent">Commission BOIT EXPRESS sur chaque vente. Copiée sur la commande à sa création :
/// un changement ne touche que les nouvelles commandes.</param>
/// <param name="MinimumAge">Âge minimum pour s'inscrire et commander.</param>
/// <param name="StoreAcceptanceTimeoutMinutes">Délai max pour qu'un magasin accepte une commande.</param>
/// <param name="DriverSearchTimeoutMinutes">Délai max de recherche d'un livreur.</param>
/// <param name="WeeklyOfferTitle">« Offre de la semaine » de l'accueil (null : pas de bannière).</param>
/// <param name="WeeklyOfferEndsOn">Dernier jour d'affichage (heure de Douala) ; null : jusqu'à ce que l'admin la retire.</param>
public sealed record PlatformSettingsResponse(
    decimal CommissionPercent,
    int MinimumAge,
    int StoreAcceptanceTimeoutMinutes,
    int DriverSearchTimeoutMinutes,
    bool MtnMobileMoneyEnabled,
    bool OrangeMoneyEnabled,
    bool CashOnDeliveryEnabled,
    DateTime UpdatedAt,
    string? UpdatedByName,
    string? WeeklyOfferTitle = null,
    string? WeeklyOfferDetails = null,
    DateOnly? WeeklyOfferEndsOn = null);

/// <summary>Moyen de paiement proposé au client (écran 09) : seuls les moyens activés dans le back office sont renvoyés.</summary>
public sealed record PaymentMethodResponse(PaymentMethod Method, string Label);

public sealed record UpdatePlatformSettingsRequest(
    decimal CommissionPercent,
    int MinimumAge,
    int StoreAcceptanceTimeoutMinutes,
    int DriverSearchTimeoutMinutes,
    bool MtnMobileMoneyEnabled,
    bool OrangeMoneyEnabled,
    bool CashOnDeliveryEnabled,
    string? WeeklyOfferTitle = null,
    string? WeeklyOfferDetails = null,
    DateOnly? WeeklyOfferEndsOn = null);

/// <summary>
/// Bannière « Offre de la semaine » de l'accueil (écran 05), saisie par l'admin dans A6.
/// HasOffer = false : pas d'offre, ou offre terminée (après WeeklyOfferEndsOn) : bannière masquée.
/// </summary>
/// <param name="Title">« -15 % sur les champagnes ».</param>
/// <param name="Details">« Jusqu'au 31 décembre ».</param>
public sealed record WeeklyOfferResponse(bool HasOffer, string? Title, string? Details)
{
    public static readonly WeeklyOfferResponse None = new(false, null, null);
}

/// <summary>Limites de l'offre de la semaine.</summary>
public static class WeeklyOffer
{
    public const int TitleMaxLength = 60;
    public const int DetailsMaxLength = 80;
}
