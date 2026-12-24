using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Contracts.Stores;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de l'espace magasin (app mobile du magasin).</summary>
public interface IStoreSpaceApi
{
    /// <summary>Inscription : crée le compte (connecté directement) et le magasin en attente de validation.</summary>
    [Post("/" + ApiRoutes.StoreSpace.Register)]
    Task<AuthResponse> RegisterAsync([Body] RegisterStoreRequest request, CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.StoreSpace.Me)]
    [Headers("Authorization: Bearer")]
    Task<StoreProfileResponse> GetMyStoreAsync(CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.StoreSpace.Me)]
    [Headers("Authorization: Bearer")]
    Task<StoreProfileResponse> UpdateMyStoreAsync([Body] UpdateStoreProfileRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.StoreSpace.OpeningHours)]
    [Headers("Authorization: Bearer")]
    Task<StoreProfileResponse> UpdateOpeningHoursAsync([Body] UpdateOpeningHoursRequest request, CancellationToken cancellationToken = default);

    /// <summary>« Fermer temporairement » / rouvrir les commandes.</summary>
    [Put("/" + ApiRoutes.StoreSpace.AcceptingOrders)]
    [Headers("Authorization: Bearer")]
    Task<StoreProfileResponse> SetAcceptingOrdersAsync([Body] SetAcceptingOrdersRequest request, CancellationToken cancellationToken = default);

    /// <summary>Dépose (ou remplace) un document : envoyer d'abord le fichier via IFilesApi (catégorie StoreDocument).</summary>
    [Post("/" + ApiRoutes.StoreSpace.Documents)]
    [Headers("Authorization: Bearer")]
    Task<StoreProfileResponse> SubmitDocumentAsync([Body] SubmitStoreDocumentRequest request, CancellationToken cancellationToken = default);
}
