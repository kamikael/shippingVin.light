using api.shippingVin.light.Data;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Contracts.Products;

namespace api.shippingVin.light.Products;

public static class ProductQueries
{
    /// <summary>
    /// Produits visibles des clients : actifs, d'un magasin lui-même visible (mêmes conditions que
    /// <see cref="StoreQueries.VisibleToPublic"/> : magasin actif, ville active). Les produits épuisés restent visibles.
    /// </summary>
    public static IQueryable<Product> VisibleToPublic(this IQueryable<Product> products) =>
        products.Where(p => p.IsActive && p.Store.Status == StoreStatus.Active && p.Store.City.Status == CityStatus.Active);

    /// <summary>
    /// Recherche « contient » dans le nom, insensible à la casse et aux accents (« heineken » trouve « Heineken 33 cl »,
    /// « rose » trouve « Rosé »). Côté base : f_unaccent(name) ILIKE motif, accéléré par l'index trigramme.
    /// </summary>
    /// <remarks>SQLite (développement) : LIKE, déjà insensible à la casse pour les lettres sans accent.</remarks>
    public static IQueryable<Product> SearchByName(this IQueryable<Product> products, string? term, DatabaseFacade database)
    {
        if (string.IsNullOrWhiteSpace(term))
        {
            return products;
        }

        var pattern = ContainsPattern(SearchFunctions.RemoveAccents(term));
        return database.IsNpgsql()
            ? products.Where(p => EF.Functions.ILike(SearchFunctions.Unaccent(p.Name), pattern, @"\"))
            : products.Where(p => EF.Functions.Like(SearchFunctions.Unaccent(p.Name), pattern, @"\"));
    }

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
