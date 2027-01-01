using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Settings;

/// <summary>Paramètres de la plateforme (écran A6).</summary>
/// <param name="CommissionPercent">Commission BOIT EXPRESS sur chaque vente. Copiée sur la commande à sa création :
/// un changement ne touche que les nouvelles commandes.</param>
/// <param name="MinimumAge">Âge minimum pour s'inscrire et commander.</param>
/// <param name="StoreAcceptanceTimeoutMinutes">Délai max pour qu'un magasin accepte une commande.</param>
/// <param name="DriverSearchTimeoutMinutes">Délai max de recherche d'un livreur.</param>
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
    string? SupportPhone = null);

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
    string? SupportPhone = null);

/// <summary>Contact du support pour « Aide et réclamations » (Profil) : numéro réglé par l'admin, null s'il n'est pas saisi.</summary>
/// <param name="PhoneNumber">Format E.164 (+237690000000) : WhatsApp ou appel.</param>
public sealed record SupportContactResponse(string? PhoneNumber);
