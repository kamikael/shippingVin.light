using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Contracts.Products;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>
/// Client Refit du catalogue public (app client, sans compte possible) : magasins d'une ville, leurs produits, fiche produit.
/// Villes et catégories : IReferenceDataApi. Les appels sont limités en débit (HTTP 429 au-delà).
/// </summary>
public interface IStoresApi
{
    /// <summary>Magasins actifs de la ville (écran 05) : ouverts d'abord, puis par nom.</summary>
    /// <param name="group">Ne garder que les magasins qui ont au moins un produit de ce groupe (Vins / Bières / Champagnes).</param>
    [Get("/" + ApiRoutes.Catalog.Stores)]
    Task<PagedResponse<StoreSummaryResponse>> GetStoresAsync(
        [Query] Guid cityId,
        [Query] CategoryGroup? group = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Recherche de l'accueil : magasins (nom) et produits (nom) de la ville, insensible à la casse et aux accents.
    /// Moins de 2 caractères : résultats vides.
    /// </summary>
    [Get("/" + ApiRoutes.Catalog.Search)]
    Task<CatalogSearchResponse> SearchAsync([Query] Guid cityId, [Query] string q, CancellationToken cancellationToken = default);

    /// <summary>
    /// Offres en cours des magasins visibles de la ville (carrousel « Offres de la semaine ») : liste vide = carrousel masqué.
    /// </summary>
    [Get("/" + ApiRoutes.Catalog.Offers)]
    Task<IReadOnlyList<StoreOfferCard>> GetOffersAsync([Query] Guid cityId, CancellationToken cancellationToken = default);

    /// <summary>En-tête du magasin (écran 06).</summary>
    [Get("/" + ApiRoutes.Catalog.StoreById)]
    Task<StoreSummaryResponse> GetStoreAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Produits actifs d'un magasin (écran 06). Les produits épuisés restent listés, marqués IsOutOfStock.</summary>
    /// <param name="group">Filtre Vins / Bières / Champagnes.</param>
    /// <param name="search">Recherche dans le nom, insensible à la casse et aux accents.</param>
    /// <param name="promo">true : uniquement les produits en promotion (section « Promotions »).</param>
    [Get("/" + ApiRoutes.Catalog.StoreProducts)]
    Task<PagedResponse<ProductSummaryResponse>> GetStoreProductsAsync(
        Guid id,
        [Query] CategoryGroup? group = null,
        [Query] Guid? categoryId = null,
        [Query] string? search = null,
        [Query] bool? promo = null,
        [Query] int page = 1,
        [Query] int pageSize = 20,
        CancellationToken cancellationToken = default);

    /// <summary>Fiche produit complète avec toutes les photos (carrousel de l'écran 07).</summary>
    [Get("/" + ApiRoutes.Catalog.ProductById)]
    Task<ProductDetailResponse> GetProductAsync(Guid id, CancellationToken cancellationToken = default);
}
