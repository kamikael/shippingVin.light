using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de la page A4 « Commandes et paiements » (back office, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminOrdersApi
{
    /// <summary>Toutes les commandes, les plus récentes d'abord, avec les compteurs des puces.</summary>
    /// <param name="search">N° de commande ou nom du client (insensible à la casse et aux accents).</param>
    [Get("/" + ApiRoutes.Admin.Orders)]
    Task<AdminOrdersResponse> GetOrdersAsync(
        [Query] AdminOrderFilter filter = AdminOrderFilter.InProgress,
        [Query] Guid? cityId = null,
        [Query] PaymentMethod? paymentMethod = null,
        [Query] string? search = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Admin.OrderById)]
    Task<AdminOrderDetailResponse> GetOrderAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// « Marquer comme remboursée » : à faire après le remboursement chez l'agrégateur. Enregistre la date et l'admin,
    /// prévient le client. Erreur possible : refund_not_pending (409).
    /// </summary>
    [Post("/" + ApiRoutes.Admin.RefundPayment)]
    Task<AdminOrderDetailResponse> MarkRefundedAsync(Guid id, CancellationToken cancellationToken = default);
}
