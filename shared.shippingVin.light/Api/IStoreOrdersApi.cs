using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des commandes reçues par le magasin connecté (rôle Store) : accueil, onglets, détail.</summary>
[Headers("Authorization: Bearer")]
public interface IStoreOrdersApi
{
    /// <summary>Accueil du magasin : tuiles du jour et « À accepter maintenant ».</summary>
    [Get("/" + ApiRoutes.StoreSpace.Dashboard)]
    Task<StoreDashboardResponse> GetDashboardAsync(CancellationToken cancellationToken = default);

    /// <summary>Un onglet de « Commandes » (Nouvelles, En cours, Terminées) et les compteurs des onglets.</summary>
    [Get("/" + ApiRoutes.StoreSpace.Orders)]
    Task<StoreOrderListResponse> GetOrdersAsync([Query] StoreOrderTab tab, CancellationToken cancellationToken = default);

    /// <summary>Détail d'une commande du magasin (404 si elle est à un autre magasin).</summary>
    [Get("/" + ApiRoutes.StoreSpace.OrderById)]
    Task<StoreOrderDetailResponse> GetOrderAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// « Marquer comme prête » : seulement « À préparer » (Mobile Money : après le paiement), sinon 409
    /// « invalid_transition ». Le livreur est prévenu.
    /// </summary>
    [Post("/" + ApiRoutes.StoreSpace.OrderReady)]
    Task MarkReadyAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Accepte la commande : elle part en recherche de livreur. Erreur possible : invalid_transition (409).</summary>
    [Post("/" + ApiRoutes.StoreSpace.AcceptOrder)]
    Task AcceptOrderAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Refuse la commande (rupture, magasin fermé, autre) : le stock revient, le client est prévenu.</summary>
    [Post("/" + ApiRoutes.StoreSpace.RejectOrder)]
    Task RejectOrderAsync(string reference, [Body] RejectOrderRequest request, CancellationToken cancellationToken = default);
}
