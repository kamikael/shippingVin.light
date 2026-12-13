using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit du catalogue public : magasins actifs et leurs produits (app client). Villes et catégories : IReferenceDataApi.</summary>
public interface IStoresApi
{
    /// <summary>Magasins actifs d'une ville, avec leur état d'ouverture (écran 05).</summary>
    [Get("/" + ApiRoutes.Stores.Base)]
    Task<IReadOnlyList<StoreSummaryResponse>> GetStoresAsync([Query] Guid? cityId, CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.Stores.ById)]
    Task<StoreSummaryResponse> GetStoreAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Produits actifs d'un magasin (écran 06). Les produits épuisés restent listés, marqués IsOutOfStock.</summary>
    /// <param name="group">Filtre Vins / Bières / Champagnes.</param>
    [Get("/" + ApiRoutes.Stores.Products)]
    Task<PagedResponse<ProductSummaryResponse>> GetStoreProductsAsync(
        Guid id,
        [Query] CategoryGroup? group = null,
        [Query] Guid? categoryId = null,
        [Query] string? search = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Fiche produit (écran 07).</summary>
    [Get("/" + ApiRoutes.Products.ById)]
    Task<ProductDetailResponse> GetProductAsync(Guid id, CancellationToken cancellationToken = default);
}
