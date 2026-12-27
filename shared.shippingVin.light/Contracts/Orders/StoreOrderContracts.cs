using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>Article d'une commande vu par le magasin. <paramref name="Stock"/> : stock actuel (détail seulement).</summary>
public sealed record StoreOrderLineResponse(Guid ProductId, string ProductName, int Quantity, decimal UnitPrice, decimal LineTotal, int? Stock = null);

/// <summary>
/// Commande dans les listes du magasin (accueil, onglets). Montants du magasin : <paramref name="Amount"/> = articles
/// (sans la livraison), <paramref name="NetAmount"/> = ce qui lui revient après la commission.
/// </summary>
/// <param name="DriverName">« Paul M. » : livreur qui a accepté ; null avant.</param>
public sealed record StoreOrderSummaryResponse(
    string Reference,
    OrderStatus Status,
    PaymentMethod PaymentMethod,
    DateTime CreatedAt,
    int ItemCount,
    decimal Amount,
    decimal NetAmount,
    IReadOnlyList<StoreOrderLineResponse> Lines,
    string? DriverName,
    DateTime? PaidAt);

/// <summary>Un onglet de « Commandes du magasin », avec les compteurs « Nouvelles (3) » et « En cours (4) ».</summary>
public sealed record StoreOrderListResponse(IReadOnlyList<StoreOrderSummaryResponse> Items, int NewCount, int InProgressCount);

/// <summary>« Détail d'une commande » (magasin) : client « Aïcha N. », ville, articles avec stock, actions possibles.</summary>
public sealed record StoreOrderDetailResponse(
    StoreOrderSummaryResponse Order,
    string ClientName,
    string CityName,
    string? RejectionReason,
    bool CanAccept,
    bool CanReject,
    bool CanMarkReady);

/// <summary>
/// « Accueil du magasin » : en-tête, interrupteur ouvert/fermé, tuiles du jour (heure de la ville du magasin) et
/// « À accepter maintenant ».
/// </summary>
/// <param name="OrdersToday">Commandes reçues aujourd'hui (hors refusées, annulées, expirées).</param>
/// <param name="SalesToday">Articles des commandes du jour payées ou en cours de préparation / livraison / livrées (FCFA).</param>
/// <param name="NetToday">SalesToday moins la commission de la plateforme.</param>
public sealed record StoreDashboardResponse(
    string StoreName,
    string? LogoUrl,
    string Address,
    string CityName,
    bool IsAcceptingOrders,
    int OrdersToday,
    int ToAccept,
    decimal SalesToday,
    decimal NetToday,
    IReadOnlyList<StoreOrderSummaryResponse> ToAcceptNow);
