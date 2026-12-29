using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Customers;

/// <summary>Ligne « client signalé » de la page A5 « Clients » (le plus récent d'abord).</summary>
/// <param name="CityName">Ville par défaut du client ; null s'il n'en a pas choisi.</param>
/// <param name="OrderReference">Commande concernée (« BX-1042 ») ; null si le signalement n'en vise aucune.</param>
public sealed record AdminCustomerReportItem(
    Guid Id,
    Guid ClientId,
    string ClientName,
    string ClientPhone,
    string? CityName,
    DateTime ClientSince,
    CustomerReportType Type,
    string? Comment,
    string? OrderReference,
    bool IsHandled,
    DateTime CreatedAt);
