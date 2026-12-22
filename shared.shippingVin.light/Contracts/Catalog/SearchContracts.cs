using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Catalog;

/// <summary>Recherche de l'accueil (« Un vin, une bière, un magasin ») dans une ville : magasins et produits.</summary>
public sealed record CatalogSearchResponse(
    IReadOnlyList<StoreSummaryResponse> Stores,
    IReadOnlyList<ProductSearchResult> Products);

/// <summary>Produit trouvé, avec son magasin (plusieurs magasins peuvent vendre le même vin).</summary>
public sealed record ProductSearchResult(
    Guid Id,
    Guid StoreId,
    string StoreName,
    string Name,
    CategoryGroup CategoryGroup,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    string? MainPhotoUrl,
    bool IsOutOfStock);

public static class CatalogSearch
{
    /// <summary>En dessous, pas de recherche (résultats vides).</summary>
    public const int MinLength = 2;

    public const int MaxStores = 10;
    public const int MaxProducts = 30;
}
