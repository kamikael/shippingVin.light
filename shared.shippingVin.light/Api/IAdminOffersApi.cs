using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de la validation des offres de la semaine (back office, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminOffersApi
{
    /// <summary>Demandes à valider d'abord (les plus anciennes en premier), puis les plus récentes ; avec les compteurs.</summary>
    [Get("/" + ApiRoutes.Admin.Offers)]
    Task<AdminOffersResponse> GetOffersAsync(
        [Query] OfferStatus? status = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Valide : l'offre s'affiche tout de suite chez les clients de la ville. Offre terminée : 409.</summary>
    [Post("/" + ApiRoutes.Admin.ApproveOffer)]
    Task<AdminOfferListItem> ApproveAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.RejectOffer)]
    Task<AdminOfferListItem> RejectAsync(Guid id, [Body] RejectOfferRequest request, CancellationToken cancellationToken = default);
}
