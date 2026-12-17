using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit du catalogue du magasin connecté (app magasin). Un produit d'un autre magasin renvoie 404.</summary>
[Headers("Authorization: Bearer")]
public interface IStoreProductsApi
{
    /// <param name="search">Recherche dans le nom (insensible à la casse).</param>
    /// <param name="group">Filtre « Vins / Bières / Champagnes » ; null = tout.</param>
    /// <param name="page">À partir de 1.</param>
    [Get("/" + ApiRoutes.StoreSpace.Products)]
    Task<PagedResponse<StoreProductListItem>> GetProductsAsync(
        [Query] string? search = null,
        [Query] Guid? categoryId = null,
        [Query] CategoryGroup? group = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    [Get("/" + ApiRoutes.StoreSpace.ProductById)]
    Task<StoreProductResponse> GetProductAsync(Guid id, CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.StoreSpace.Products)]
    Task<StoreProductResponse> CreateProductAsync([Body] CreateProductRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.StoreSpace.ProductById)]
    Task<StoreProductResponse> UpdateProductAsync(Guid id, [Body] UpdateProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Supprime le produit, ou le désactive s'il a déjà été commandé.</summary>
    [Delete("/" + ApiRoutes.StoreSpace.ProductById)]
    Task<DeleteProductResponse> DeleteProductAsync(Guid id, CancellationToken cancellationToken = default);

    [Patch("/" + ApiRoutes.StoreSpace.ProductStock)]
    Task<StoreProductResponse> AdjustStockAsync(Guid id, [Body] AdjustStockRequest request, CancellationToken cancellationToken = default);

    [Patch("/" + ApiRoutes.StoreSpace.ProductActive)]
    Task<StoreProductResponse> SetActiveAsync(Guid id, [Body] SetProductActiveRequest request, CancellationToken cancellationToken = default);

    /// <summary>Ajoute une photo (6 maximum). Envoyer d'abord le fichier via IFilesApi (catégorie Product).</summary>
    [Post("/" + ApiRoutes.StoreSpace.ProductPhotos)]
    Task<StoreProductResponse> AddPhotoAsync(Guid id, [Body] AddProductPhotoRequest request, CancellationToken cancellationToken = default);

    [Delete("/" + ApiRoutes.StoreSpace.ProductPhotoById)]
    Task<StoreProductResponse> DeletePhotoAsync(Guid id, Guid photoId, CancellationToken cancellationToken = default);

    /// <summary>Nouvel ordre des photos : la 1re devient la photo principale vue par les clients.</summary>
    [Put("/" + ApiRoutes.StoreSpace.ProductPhotosOrder)]
    Task<StoreProductResponse> ReorderPhotosAsync(Guid id, [Body] ReorderProductPhotosRequest request, CancellationToken cancellationToken = default);
}
