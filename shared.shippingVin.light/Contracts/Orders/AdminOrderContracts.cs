using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>Ligne du tableau A4 : N°, heure, client, magasin, livreur, montant, paiement, statut.</summary>
/// <param name="ClientName">« Aïcha N. ».</param>
/// <param name="DriverName">« Paul M. » ; null tant qu'aucun livreur n'a accepté.</param>
/// <param name="PaymentStatus">Où en est le paiement : à venir, en attente de validation, payé, à rembourser, remboursé…</param>
public sealed record AdminOrderListItem(
    string Reference,
    DateTime CreatedAt,
    string ClientName,
    string StoreName,
    string CityName,
    string? DriverName,
    decimal Total,
    PaymentMethod PaymentMethod,
    PaymentStatus PaymentStatus,
    OrderStatus Status);

/// <summary>Compteurs des puces : En cours (28), Livrées, Refusées et annulées, À rembourser (1).</summary>
public sealed record AdminOrderCounts(int InProgress, int Delivered, int Stopped, int ToRefund);

public sealed record AdminOrdersResponse(PagedResponse<AdminOrderListItem> Page, AdminOrderCounts Counts);

/// <summary>Une tentative de paiement, vue par l'admin (remboursement : date et admin).</summary>
public sealed record AdminPaymentResponse(
    Guid Id,
    PaymentMethod Method,
    decimal Amount,
    PaymentStatus Status,
    string? ProviderReference,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime? ConfirmedAt,
    DateTime? RefundedAt,
    string? RefundedByName);

/// <summary>Panneau de droite de la page A4.</summary>
public sealed record AdminOrderDetailResponse(
    AdminOrderListItem Order,
    string? ClientPhone,
    string StorePhone,
    string? RejectionReason,
    IReadOnlyList<OrderLineResponse> Lines,
    decimal Subtotal,
    decimal DeliveryFee,
    IReadOnlyList<AdminPaymentResponse> Payments);
