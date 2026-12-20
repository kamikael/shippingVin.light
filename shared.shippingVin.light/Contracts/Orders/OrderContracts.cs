using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>
/// Commande passée depuis le panier (écran 09). Ne contient aucun prix : sous-total, frais, total et commission
/// sont calculés par l'API à partir des prix en base. Un prix ajouté à la requête est ignoré.
/// </summary>
public sealed record CreateOrderRequest(
    Guid StoreId,
    IReadOnlyList<OrderLineRequest> Lines,
    PaymentMethod PaymentMethod,
    DeliveryAddressRequest Delivery);

public sealed record OrderLineRequest(Guid ProductId, int Quantity);

/// <summary>
/// Adresse de livraison, copiée sur la commande. Position GPS facultative (sans GPS ou permission refusée),
/// mais alors le repère est obligatoire.
/// </summary>
/// <param name="Landmark">Repère / indications : « face pharmacie du Rond-point, portail bleu ».</param>
/// <param name="Phone">Téléphone à appeler par le livreur.</param>
public sealed record DeliveryAddressRequest(double? Latitude, double? Longitude, string? Landmark, string Phone);

public sealed record CancelOrderRequest(string? Reason);

public sealed record OrderLineResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record DeliveryAddressResponse(double? Latitude, double? Longitude, string? Landmark, string Phone);

/// <summary>Une étape franchie par la commande (suivi).</summary>
public sealed record OrderStatusChangeResponse(OrderStatus Status, DateTime At, string? Reason);

/// <summary>Détail d'une commande, vu par son client (écrans 08b et suivi).</summary>
/// <param name="CanCancel">Le client peut encore annuler (avant paiement).</param>
public sealed record OrderResponse(
    Guid Id,
    string Reference,
    OrderStatus Status,
    Guid StoreId,
    string StoreName,
    PaymentMethod PaymentMethod,
    decimal Subtotal,
    decimal DeliveryFee,
    decimal Total,
    IReadOnlyList<OrderLineResponse> Lines,
    DeliveryAddressResponse Delivery,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime? StoreAcceptedAt,
    DateTime? DriverAcceptedAt,
    DateTime? PaidAt,
    DateTime? DeliveredAt,
    bool CanCancel,
    IReadOnlyList<OrderStatusChangeResponse> History);

/// <summary>Ligne de la liste « Commandes » du client.</summary>
public sealed record OrderSummaryResponse(
    Guid Id,
    string Reference,
    OrderStatus Status,
    string StoreName,
    decimal Total,
    int ItemCount,
    DateTime CreatedAt);
