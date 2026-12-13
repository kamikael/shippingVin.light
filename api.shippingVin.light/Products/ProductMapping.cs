using api.shippingVin.light.Stores;
using shared.shippingVin.light.Contracts.Products;

namespace api.shippingVin.light.Products;

public static class ProductQueries
{
    /// <summary>
    /// Produits visibles des clients : actifs, d'un magasin lui-même visible (actif, ville active).
    /// Les produits épuisés restent visibles (marqués « Épuisé »).
    /// </summary>
    public static IQueryable<Product> VisibleToPublic(this IQueryable<Product> products, IQueryable<Store> stores) =>
        products.Where(p => p.IsActive && stores.VisibleToPublic().Any(s => s.Id == p.StoreId));

    /// <summary>Motif ILIKE « contient », avec échappement de % et _ saisis par l'utilisateur.</summary>
    public static string ContainsPattern(string term) =>
        "%" + term.Trim().Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_") + "%";
}

public static class ProductMapping
{
    public static string? MainPhotoUrl(this Product product) =>
        product.Photos.OrderBy(ph => ph.SortOrder).FirstOrDefault()?.Url;

    /// <summary>Nécessite Category et Photos chargés.</summary>
    public static StoreProductResponse ToStoreResponse(this Product p) => new(
        p.Id,
        p.Name,
        p.CategoryId,
        p.Category.Name,
        p.Description,
        p.Price,
        p.PromoPrice,
        p.VolumeCl,
        p.AlcoholDegree,
        p.Vintage,
        p.Country,
        p.Stock,
        p.IsActive,
        p.Stock == 0,
        p.MainPhotoUrl(),
        p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => new ProductPhotoResponse(ph.Id, ph.Url, ph.SortOrder)).ToList(),
        p.CreatedAt,
        p.UpdatedAt);

    /// <summary>Nécessite Category, Store et Photos chargés.</summary>
    public static ProductDetailResponse ToDetail(this Product p) => new(
        p.Id,
        p.StoreId,
        p.Store.Name,
        p.Name,
        p.CategoryId,
        p.Category.Name,
        p.Category.Group,
        p.Description,
        p.Price,
        p.PromoPrice,
        p.VolumeCl,
        p.AlcoholDegree,
        p.Vintage,
        p.Country,
        p.Stock,
        p.Stock == 0,
        p.Stock > 0,
        p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).ToList());

    /// <summary>Renumérote les photos 0, 1, 2… dans l'ordre donné.</summary>
    public static void Renumber(this IEnumerable<ProductPhoto> orderedPhotos)
    {
        var i = 0;
        foreach (var photo in orderedPhotos)
        {
            photo.SortOrder = i++;
        }
    }
}
