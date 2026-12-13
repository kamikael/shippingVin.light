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
    string? UpdatedByName);

public sealed record UpdatePlatformSettingsRequest(
    decimal CommissionPercent,
    int MinimumAge,
    int StoreAcceptanceTimeoutMinutes,
    int DriverSearchTimeoutMinutes,
    bool MtnMobileMoneyEnabled,
    bool OrangeMoneyEnabled,
    bool CashOnDeliveryEnabled);
