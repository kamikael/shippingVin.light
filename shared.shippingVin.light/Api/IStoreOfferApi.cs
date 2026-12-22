using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Offers;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de l'offre de la semaine du magasin connecté (app magasin).</summary>
[Headers("Authorization: Bearer")]
public interface IStoreOfferApi
{
    [Get("/" + ApiRoutes.StoreSpace.Offer)]
    Task<MyStoreOfferResponse> GetMyOfferAsync(CancellationToken cancellationToken = default);

    /// <summary>Envoie la demande (ou remplace l'offre actuelle) : elle attend la validation de l'admin.</summary>
    [Put("/" + ApiRoutes.StoreSpace.Offer)]
    Task<MyStoreOfferResponse> SaveMyOfferAsync([Body] SaveStoreOfferRequest request, CancellationToken cancellationToken = default);

    /// <summary>Retire l'offre de l'accueil des clients.</summary>
    [Delete("/" + ApiRoutes.StoreSpace.Offer)]
    Task<MyStoreOfferResponse> DeleteMyOfferAsync(CancellationToken cancellationToken = default);
}
