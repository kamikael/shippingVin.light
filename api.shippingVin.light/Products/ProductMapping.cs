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
    /// <see cref="StoreQueries.VisibleToPublic"/> : magasin actif, vendant dans une ville active). Les produits épuisés restent visibles.
    /// </summary>
    public static IQueryable<Product> VisibleToPublic(this IQueryable<Product> products) =>
        products.Where(p => p.IsActive && p.Store.Status == StoreStatus.Active && p.Store.Cities.Any(c => c.City.Status == CityStatus.Active));

    /// <summary>
    /// Recherche « contient » dans le nom, insensible à la casse et aux accents (« heineken » trouve « Heineken 33 cl »,
    /// « rose » trouve « Rosé »). Chaque mot saisi doit figurer dans le nom, dans n'importe quel ordre, et les tirets
    /// ou apostrophes comptent comme des espaces (« saint emilion » trouve « Saint-Émilion »).
    /// Côté base : f_unaccent(name) ILIKE motif (un par mot), accéléré par l'index trigramme.
    /// </summary>
    /// <remarks>SQLite (développement) : LIKE, déjà insensible à la casse pour les lettres sans accent.</remarks>
    public static IQueryable<Product> SearchByName(this IQueryable<Product> products, string? term, DatabaseFacade database)
    {
        foreach (var pattern in WordPatterns(term))
        {
            products = database.IsNpgsql()
                ? products.Where(p => EF.Functions.ILike(SearchFunctions.Unaccent(p.Name), pattern, @"\"))
                : products.Where(p => EF.Functions.Like(SearchFunctions.Unaccent(p.Name), pattern, @"\"));
        }

        return products;
    }

    /// <summary>Nombre max de mots pris en compte (protège la base contre une saisie démesurée).</summary>
    public const int MaxSearchWords = 5;

    private static readonly char[] WordSeparators = [' ', '\t', '-', '\'', '’', '.', ',', '/'];

    /// <summary>
    /// Un motif « contient » par mot saisi (sans accents) ; aucun si la saisie est vide.
    /// Les séparateurs (espace, tiret, apostrophe, point, virgule, barre) découpent ; % et _ restent littéraux.
    /// </summary>
    public static IReadOnlyList<string> WordPatterns(string? term) =>
        string.IsNullOrWhiteSpace(term)
            ? []
            : SearchFunctions.RemoveAccents(term)
                .Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(MaxSearchWords)
                .Select(ContainsPattern)
                .ToList();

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
        p.Region,
        p.Brand,
        p.Grapes,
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
