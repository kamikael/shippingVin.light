using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Catalog;

/// <summary>
/// Base SQLite en mémoire, créée par les migrations SQLite : vérifie les migrations de développement
/// et le comportement réel des requêtes du catalogue sur des données.
/// </summary>
public sealed class SqliteCatalogTests : IDisposable
{
    private static readonly Guid Douala = Guid.Parse("0193b6a0-0000-7000-8000-0000000000c1");

    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;

    public SqliteCatalogTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        SqliteFunctionsInterceptor.Register(_connection);

        _db = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(_connection)
            .UseSnakeCaseNamingConvention()
            .Options);
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public void Migrations_seed_reference_data()
    {
        Assert.Equal(2, _db.Cities.Count());
        Assert.True(_db.Categories.Count() >= 7);
        Assert.Single(_db.PlatformSettings);
    }

    [Theory]
    [InlineData("heineken", "Heineken 33 cl")]
    [InlineData("HEINEKEN 33", "Heineken 33 cl")]
    [InlineData("rose", "Rosé d'Anjou")]
    [InlineData("chateau", "Château Margaux")]
    [InlineData("Château", "Château Margaux")]
    [InlineData("saint emilion", "Saint-Émilion Grand Cru")]
    [InlineData("SAINT-ÉMILION", "Saint-Émilion Grand Cru")]
    [InlineData("grand cru saint", "Saint-Émilion Grand Cru")]
    [InlineData("rose d anjou", "Rosé d'Anjou")]
    [InlineData("rosé d’anjou", "Rosé d'Anjou")]
    public async Task Search_ignores_case_accents_and_separators(string term, string expected)
    {
        var store = await SeedStoreAsync("Cave Akwa");
        await SeedProductsAsync(store, "Heineken 33 cl", "Rosé d'Anjou", "Château Margaux", "Saint-Émilion Grand Cru");

        var names = await _db.Products.Where(p => p.StoreId == store.Id)
            .SearchByName(term, _db.Database)
            .Select(p => p.Name)
            .ToListAsync();

        Assert.Equal([expected], names);
    }

    [Fact]
    public async Task Every_word_must_be_in_the_name()
    {
        var store = await SeedStoreAsync("Cave Deido");
        await SeedProductsAsync(store, "Heineken 33 cl", "Heineken 50 cl", "Castel 33 cl");

        var names = await _db.Products.SearchByName("heineken 33", _db.Database).Select(p => p.Name).ToListAsync();

        Assert.Equal(["Heineken 33 cl"], names);
    }

    [Fact]
    public async Task Search_treats_percent_literally()
    {
        var store = await SeedStoreAsync("Cave Bonapriso");
        await SeedProductsAsync(store, "Heineken 33 cl", "Jus 100% fruit");

        var names = await _db.Products.SearchByName("%", _db.Database).Select(p => p.Name).ToListAsync();

        Assert.Equal(["Jus 100% fruit"], names);
    }

    [Fact]
    public async Task Promo_must_stay_below_price_with_numeric_comparison()
    {
        // En TEXT, '600' < '5000' serait faux : la conversion en REAL rend la contrainte correcte.
        var store = await SeedStoreAsync("Cave Deido");
        await SeedProductsAsync(store, "Castel 65 cl");
        var product = await _db.Products.SingleAsync(p => p.StoreId == store.Id);

        product.Price = 5000;
        product.PromoPrice = 600;
        await _db.SaveChangesAsync();

        product.PromoPrice = 6000;
        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    [Fact]
    public async Task Store_cards_count_active_products_and_filter_by_group()
    {
        var beerStore = await SeedStoreAsync("Bière Express");
        await SeedProductsAsync(beerStore, "Heineken 33 cl", "Castel 65 cl");
        var hidden = await SeedStoreAsync("Cave en attente", StoreStatus.Pending);
        await SeedProductsAsync(hidden, "Heineken 33 cl");

        var beer = await _db.Categories.Where(c => c.Group == CategoryGroup.Beer).Select(c => c.Id).FirstAsync();
        await _db.Products.ExecuteUpdateAsync(s => s.SetProperty(p => p.CategoryId, beer));

        var cards = await _db.Stores.VisibleToPublic()
            .SellingIn(Douala)
            .Where(s => _db.Products.Any(p => p.StoreId == s.Id && p.IsActive && p.Category.Group == CategoryGroup.Beer))
            .SelectCards(_db.Products)
            .ToListAsync();

        var card = Assert.Single(cards);
        Assert.Equal("Bière Express", card.Name);
        Assert.Equal(2, card.ProductsCount);
        Assert.Equal(7, card.OpeningHours.Count);
    }

    [Fact]
    public async Task Home_search_finds_stores_and_products_of_the_city_only()
    {
        var plateau = await SeedStoreAsync("Cave du Plateau");
        var cellier = await SeedStoreAsync("Le Cellier Bonapriso");
        var suspended = await SeedStoreAsync("Cave Suspendue", StoreStatus.Suspended);
        var yaounde = await SeedStoreAsync("Cave de Yaoundé");
        yaounde.Cities = [new StoreCity { CityId = Guid.Parse("0193b6a0-0000-7000-8000-0000000000c2") }];
        await _db.SaveChangesAsync();
        await SeedProductsAsync(plateau, "Champagne Brut", "Heineken 33 cl");
        await SeedProductsAsync(cellier, "Champagne Rosé");
        await SeedProductsAsync(suspended, "Champagne Caché");
        await SeedProductsAsync(yaounde, "Champagne Yaoundé");

        var byProduct = await Controller().Search(Douala, "champagne", default);
        var byStore = await Controller().Search(Douala, "cave", default);

        Assert.Equal(["Champagne Brut", "Champagne Rosé"], byProduct.Products.Select(p => p.Name).Order());
        Assert.Equal("Cave du Plateau", byProduct.Products.Single(p => p.Name == "Champagne Brut").StoreName);
        Assert.Empty(byProduct.Stores);
        Assert.Equal(["Cave du Plateau"], byStore.Stores.Select(s => s.Name));
    }

    [Fact]
    public async Task Home_search_needs_two_characters()
    {
        var store = await SeedStoreAsync("Cave du Plateau");
        await SeedProductsAsync(store, "Champagne Brut");

        var result = await Controller().Search(Douala, " c ", default);

        Assert.Empty(result.Stores);
        Assert.Empty(result.Products);
    }

    private Controllers.CatalogController Controller() => new(
        _db,
        TimeProvider.System,
        new api.shippingVin.light.Offers.StoreOfferService(
            _db, TimeProvider.System, Microsoft.Extensions.Logging.Abstractions.NullLogger<api.shippingVin.light.Offers.StoreOfferService>.Instance));

    private async Task<Store> SeedStoreAsync(string name, StoreStatus status = StoreStatus.Active)
    {
        var owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" };
        var store = new Store
        {
            Owner = owner,
            Name = name,
            PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999),
            Address = "Akwa, Douala",
            Cities = [new StoreCity { CityId = Douala }],
            Status = status,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        _db.Stores.Add(store);
        await _db.SaveChangesAsync();
        return store;
    }

    private async Task SeedProductsAsync(Store store, params string[] names)
    {
        var category = await _db.Categories.Select(c => c.Id).FirstAsync();
        foreach (var name in names)
        {
            _db.Products.Add(new Product
            {
                StoreId = store.Id,
                CategoryId = category,
                Name = name,
                Price = 1000,
                Stock = 10,
                IsActive = true,
            });
        }

        await _db.SaveChangesAsync();
    }
}
