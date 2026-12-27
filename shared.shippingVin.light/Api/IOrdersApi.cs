using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Orders;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des commandes du client connecté (rôle Client).</summary>
public interface IOrdersApi
{
    /// <summary>
    /// Passe la commande (écran 09). Erreurs possibles (code) : store_closed, store_unavailable,
    /// product_unavailable, out_of_stock, payment_method_disabled,
    /// address_out_of_zone (position hors de la zone de livraison de la ville du magasin).
    /// </summary>
    [Post("/" + ApiRoutes.Orders.Base)]
    Task<OrderResponse> CreateAsync([Body] CreateOrderRequest request, CancellationToken cancellationToken = default);

    /// <summary>Mes commandes, les plus récentes d'abord.</summary>
    [Get("/" + ApiRoutes.Orders.Mine)]
    Task<PagedResponse<OrderSummaryResponse>> GetMineAsync(
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Orders.ById)]
    Task<OrderResponse> GetAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// « Me localiser » depuis le suivi (écran 11b) : position et repère de livraison indiqués après la commande.
    /// Erreurs possibles (code) : location_locked (409, livreur déjà parti), address_out_of_zone.
    /// </summary>
    [Put("/" + ApiRoutes.Orders.Location)]
    Task<OrderResponse> SetLocationAsync(string reference, [Body] UpdateDeliveryLocationRequest request, CancellationToken cancellationToken = default);

    /// <summary>Annulation par le client, seulement avant paiement (sinon 409 « invalid_transition »).</summary>
    [Post("/" + ApiRoutes.Orders.Cancel)]
    Task<OrderResponse> CancelAsync(string reference, [Body] CancelOrderRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Mobile Money ↔ paiement à la livraison, tant que la commande n'est pas payée.
    /// Erreurs possibles (code) : payment_method_locked (409), payment_method_disabled.
    /// </summary>
    [Post("/" + ApiRoutes.Orders.PaymentMethod)]
    Task<OrderResponse> ChangePaymentMethodAsync(string reference, [Body] ChangePaymentMethodRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Reçu d'une commande payée ou livrée (écran 11c, bouton « Voir le reçu »).
    /// Erreurs possibles (code) : receipt_not_available (409, pas encore payée), order_not_found (404).
    /// </summary>
    [Get("/" + ApiRoutes.Orders.Receipt)]
    Task<OrderReceiptResponse> GetReceiptAsync(string reference, CancellationToken cancellationToken = default);
}
