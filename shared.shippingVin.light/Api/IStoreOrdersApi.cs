using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des commandes reçues par le magasin connecté (rôle Store, écran MagCommande).</summary>
[Headers("Authorization: Bearer")]
public interface IStoreOrdersApi
{
    /// <summary>Accepte la commande : elle part en recherche de livreur. Erreur possible : invalid_transition (409).</summary>
    [Post("/" + ApiRoutes.StoreSpace.AcceptOrder)]
    Task AcceptOrderAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>Refuse la commande (rupture, magasin fermé, autre) : le stock revient, le client est prévenu.</summary>
    [Post("/" + ApiRoutes.StoreSpace.RejectOrder)]
    Task RejectOrderAsync(string reference, [Body] RejectOrderRequest request, CancellationToken cancellationToken = default);
}
