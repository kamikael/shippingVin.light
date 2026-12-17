using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de la gestion des magasins (back office, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminStoresApi
{
    /// <summary>Tableau A2 : demandes à valider d'abord, puis les plus récentes ; avec les compteurs par statut.</summary>
    /// <param name="search">Recherche dans le nom (insensible à la casse et aux accents).</param>
    [Get("/" + ApiRoutes.Admin.Stores)]
    Task<AdminStoresResponse> GetStoresAsync(
        [Query] StoreStatus? status = null,
        [Query] Guid? cityId = null,
        [Query] string? search = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Admin.StoreById)]
    Task<AdminStoreDetailResponse> GetStoreAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.ApproveStore)]
    Task<AdminStoreDetailResponse> ApproveAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.RejectStore)]
    Task<AdminStoreDetailResponse> RejectAsync(Guid id, [Body] RejectStoreRequest request, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.SuspendStore)]
    Task<AdminStoreDetailResponse> SuspendAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.ReactivateStore)]
    Task<AdminStoreDetailResponse> ReactivateAsync(Guid id, CancellationToken cancellationToken = default);
}
