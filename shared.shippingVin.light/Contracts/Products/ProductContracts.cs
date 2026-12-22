using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Products;

// ---------- Espace magasin ----------

/// <summary>Champs d'un produit communs à la création et à la modification (validés par les mêmes règles).</summary>
public interface IProductFields
{
    string Name { get; }
    Guid CategoryId { get; }
    string? Description { get; }

    /// <summary>Prix en FCFA, sans décimales, supérieur à 0.</summary>
    decimal Price { get; }

    /// <summary>Prix promotionnel (FCFA), inférieur au prix ; null = pas de promo.</summary>
    decimal? PromoPrice { get; }

    int? VolumeCl { get; }

    /// <summary>Degré d'alcool (% vol.), une décimale.</summary>
    decimal? AlcoholDegree { get; }

    int? Vintage { get; }
    string? Country { get; }

    /// <summary>Région ou appellation : « Bordeaux », « Champagne », « Douala ».</summary>
    string? Region { get; }

    /// <summary>Marque ou domaine : « Domaine des Collines », « Heineken ».</summary>
    string? Brand { get; }

    /// <summary>Cépage(s), surtout pour les vins : « Merlot, Cabernet ».</summary>
    string? Grapes { get; }

    int Stock { get; }

    /// <summary>true exige au moins une photo.</summary>
    bool IsActive { get; }
}

/// <param name="PhotoUrls">Optionnel : 1 à 6 URL renvoyées par l'envoi de fichier (catégorie Product), dans l'ordre (la 1re = principale).
/// Permet de créer un produit directement actif.</param>
public sealed record CreateProductRequest(
    string Name,
    Guid CategoryId,
    string? Description,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    decimal? AlcoholDegree,
    int? Vintage,
    string? Country,
    string? Region,
    string? Brand,
    string? Grapes,
    int Stock,
    bool IsActive,
    IReadOnlyList<string>? PhotoUrls = null) : IProductFields;

public sealed record UpdateProductRequest(
    string Name,
    Guid CategoryId,
    string? Description,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    decimal? AlcoholDegree,
    int? Vintage,
    string? Country,
    string? Region,
    string? Brand,
    string? Grapes,
    int Stock,
    bool IsActive) : IProductFields;

/// <param name="Delta">Variation du stock : positive (réassort) ou négative (casse, vente hors appli). Le stock ne descend jamais sous 0.</param>
public sealed record AdjustStockRequest(int Delta);

/// <param name="IsActive">false : produit masqué des clients sans être supprimé.</param>
public sealed record SetProductActiveRequest(bool IsActive);

/// <param name="Url">URL renvoyée par l'envoi de fichier (catégorie Product).</param>
public sealed record AddProductPhotoRequest(string Url);

/// <param name="PhotoIds">Toutes les photos du produit, dans le nouvel ordre : la 1re devient la photo principale.</param>
public sealed record ReorderProductPhotosRequest(IReadOnlyList<Guid> PhotoIds);

/// <param name="SortOrder">0 = photo principale.</param>
public sealed record ProductPhotoResponse(Guid Id, string Url, int SortOrder);

/// <summary>Produit tel que le gère le magasin.</summary>
public sealed record StoreProductResponse(
    Guid Id,
    string Name,
    Guid CategoryId,
    string CategoryName,
    string? Description,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    decimal? AlcoholDegree,
    int? Vintage,
    string? Country,
    string? Region,
    string? Brand,
    string? Grapes,
    int Stock,
    bool IsActive,
    bool IsOutOfStock,
    string? MainPhotoUrl,
    IReadOnlyList<ProductPhotoResponse> Photos,
    DateTime CreatedAt,
    DateTime UpdatedAt);

/// <param name="VolumeCl">Contenance (cl), affichée sous le nom (« Vin rouge · 75 cl »).</param>
public sealed record StoreProductListItem(
    Guid Id,
    string Name,
    string CategoryName,
    decimal Price,
    decimal? PromoPrice,
    int Stock,
    bool IsActive,
    bool IsOutOfStock,
    string? MainPhotoUrl,
    int PhotosCount,
    int? VolumeCl);

/// <param name="Deleted">true : supprimé. false : déjà commandé, donc désactivé (masqué) au lieu d'être supprimé.</param>
public sealed record DeleteProductResponse(bool Deleted);

// ---------- Catalogue client ----------

/// <summary>Produit dans la liste d'un magasin (écran 06).</summary>
/// <param name="IsOutOfStock">Stock à 0 : affiché « Épuisé », non commandable.</param>
/// <param name="PromoPrice">Prix promotionnel si le produit est en promotion (section « Promotions »), sinon null.</param>
public sealed record ProductSummaryResponse(
    Guid Id,
    Guid StoreId,
    string Name,
    Guid CategoryId,
    string CategoryName,
    CategoryGroup CategoryGroup,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    int? Vintage,
    string? Country,
    string? MainPhotoUrl,
    bool IsOutOfStock);

/// <summary>Fiche produit (écran 07).</summary>
/// <param name="PhotoUrls">Photos dans l'ordre choisi par le magasin (la 1re = principale).</param>
/// <param name="IsStoreOpen">Le magasin prend des commandes en ce moment.</param>
/// <param name="IsOrderable">false si épuisé ou magasin fermé : le bouton « Ajouter » est désactivé.</param>
public sealed record ProductDetailResponse(
    Guid Id,
    Guid StoreId,
    string StoreName,
    string Name,
    Guid CategoryId,
    string CategoryName,
    CategoryGroup CategoryGroup,
    string? Description,
    decimal Price,
    decimal? PromoPrice,
    int? VolumeCl,
    decimal? AlcoholDegree,
    int? Vintage,
    string? Country,
    string? Region,
    string? Brand,
    string? Grapes,
    int Stock,
    bool IsOutOfStock,
    bool IsStoreOpen,
    bool IsOrderable,
    IReadOnlyList<string> PhotoUrls);

/// <summary>Longueurs maximales des champs texte d'un produit (API et formulaire du magasin).</summary>
public static class ProductText
{
    public const int CountryMaxLength = 60;
    public const int RegionMaxLength = 80;
    public const int BrandMaxLength = 80;
    public const int GrapesMaxLength = 120;
}
