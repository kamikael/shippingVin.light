using api.shippingVin.light.Data;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Catalog;

/// <summary>
/// Vérifie que les requêtes du catalogue se traduisent en SQL PostgreSQL (sans base : ToQueryString ne se connecte pas).
/// Une requête non traduisible échouerait ici plutôt qu'en production.
/// </summary>
public sealed class CatalogQueryTests : IDisposable
{
    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql("Host=localhost;Database=unused")
        .UseSnakeCaseNamingConvention()
        .Options);

    public void Dispose() => _db.Dispose();

    [Theory]
    [InlineData("Rosé", "Rose")]
    [InlineData("Château Mouton", "Chateau Mouton")]
    [InlineData("Heineken 33 cl", "Heineken 33 cl")]
    [InlineData("ÉPUISÉ", "EPUISE")]
    public void RemoveAccents_strips_diacritics(string input, string expected) =>
        Assert.Equal(expected, SearchFunctions.RemoveAccents(input));

    [Fact]
    public void ContainsPattern_escapes_wildcards() =>
        Assert.Equal(@"%100\% pur\_malt%", ProductQueries.ContainsPattern(" 100% pur_malt "));

    [Fact]
    public void SearchByName_uses_unaccent_ilike_on_unaccented_term()
    {
        var sql = _db.Products.SearchByName("Hèineken", _db.Database).ToQueryString();

        Assert.Contains("f_unaccent(p.name) ILIKE", sql);
        Assert.Contains("%Heineken%", sql);
    }

    [Theory]
    [InlineData("saint-émilion", new[] { "%saint%", "%emilion%" })]
    [InlineData("  rosé  d'anjou ", new[] { "%rose%", "%d%", "%anjou%" })]
    [InlineData("Heineken heineken", new[] { "%Heineken%" })]
    [InlineData("- ' /", new string[0])]
    [InlineData("a b c d e f g", new[] { "%a%", "%b%", "%c%", "%d%", "%e%" })]
    public void WordPatterns_split_on_separators(string term, string[] expected) =>
        Assert.Equal(expected, ProductQueries.WordPatterns(term));

    [Fact]
    public void SearchByName_without_term_adds_no_filter()
    {
        var sql = _db.Products.SearchByName("  ", _db.Database).ToQueryString();

        Assert.DoesNotContain("ILIKE", sql);
    }

    [Fact]
    public void Store_cards_translate_in_a_single_query()
    {
        var cityId = Guid.NewGuid();
        var group = CategoryGroup.Beer;
        var sql = _db.Stores.AsNoTracking().VisibleToPublic()
            .SellingIn(cityId)
            .Where(s => _db.Products.Any(p => p.StoreId == s.Id && p.IsActive && p.Category.Group == group))
            .SelectCards(_db.Products)
            .ToQueryString();

        Assert.Contains("count(*)", sql);
        Assert.Contains("store_opening_hours", sql);
    }

    [Fact]
    public void Public_products_translate()
    {
        var sql = _db.Products.AsNoTracking()
            .VisibleToPublic()
            .Where(p => p.PromoPrice != null)
            .SearchByName("heineken", _db.Database)
            .OrderBy(p => p.Stock == 0).ThenBy(p => p.Name)
            .Select(p => new { p.Id, Main = p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).FirstOrDefault() })
            .Take(20)
            .ToQueryString();

        Assert.Contains("promo_price IS NOT NULL", sql);
        Assert.Contains("LIMIT", sql);
    }

    [Fact]
    public void Product_detail_translates_with_photos_and_store_hours()
    {
        var id = Guid.NewGuid();
        var sql = _db.Products.AsNoTracking()
            .VisibleToPublic()
            .Where(p => p.Id == id)
            .Select(p => new
            {
                p.Id,
                StoreName = p.Store.Name,
                PhotoUrls = p.Photos.OrderBy(ph => ph.SortOrder).Select(ph => ph.Url).ToList(),
                TimeZoneId = p.Store.Cities.OrderBy(c => c.City.Name).Select(c => c.City.TimeZoneId).FirstOrDefault(),
                OpeningHours = p.Store.OpeningHours
                    .Select(h => new shared.shippingVin.light.Contracts.Stores.OpeningHoursDto(h.DayOfWeek, h.Opens, h.Closes, h.IsClosed))
                    .ToList(),
            })
            .AsSplitQuery()
            .ToQueryString();

        Assert.Contains("is_active", sql);
    }
}
