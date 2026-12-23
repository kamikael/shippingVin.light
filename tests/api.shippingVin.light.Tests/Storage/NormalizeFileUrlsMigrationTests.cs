using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Storage;

/// <summary>Migration NormalizeFileUrls : les URL absolues enregistrées avant le correctif deviennent des chemins.</summary>
public sealed class NormalizeFileUrlsMigrationTests : IDisposable
{
    private const string Before = "20261217231142_AddUserCity";

    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;

    public NormalizeFileUrlsMigrationTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        SqliteFunctionsInterceptor.Register(_connection);
        _db = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(_connection)
            .UseSnakeCaseNamingConvention()
            .Options);
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Absolute_urls_become_paths_and_paths_are_untouched()
    {
        await _db.GetService<IMigrator>().MigrateAsync(Before);

        var owner = new AppUser { UserName = "cave", Email = "cave@test.cm", PhoneNumber = "+237670000099", FullName = "Cave", SecurityStamp = "s" };
        _db.Users.Add(owner);
        await _db.SaveChangesAsync();

        // Magasin, document, produit et photos en SQL, avec les colonnes de l'époque : le modèle actuel a changé depuis
        // (villes du magasin dans store_cities, colonnes produit ajoutées).
        var storeId = Guid.NewGuid();
        await _db.Database.ExecuteSqlRawAsync(
            "INSERT INTO stores (id, owner_id, name, phone_number, address, city_id, latitude, longitude, logo_url, facade_photo_url, " +
            "status, is_accepting_orders, created_at, updated_at) VALUES ({0}, {1}, 'Cave Akwa', '+237670000099', 'Akwa', {2}, 4.05, 9.7, " +
            "'http://10.0.2.2:5046/uploads/stores/logo.jpg', '/uploads/stores/facade.jpg', 1, 1, '2026-12-17 00:00:00', '2026-12-17 00:00:00')",
            Text(storeId), Text(owner.Id), Text(CityConfiguration.DoualaId));
        await _db.Database.ExecuteSqlRawAsync(
            "INSERT INTO store_documents (id, store_id, type, file_url, created_at, updated_at) " +
            "VALUES ({0}, {1}, 1, 'http://localhost:5046/api/v1/files/private/rccm.pdf', '2026-12-17 00:00:00', '2026-12-17 00:00:00')",
            Text(Guid.NewGuid()), Text(storeId));

        // Produit et photos en SQL, avec les colonnes de l'époque : le modèle actuel a des colonnes que ce schéma n'a pas encore.
        var category = await _db.Categories.Select(c => c.Id).FirstAsync();
        var productId = Guid.NewGuid();
        await _db.Database.ExecuteSqlRawAsync(
            "INSERT INTO products (id, store_id, category_id, name, price, stock, is_active, created_at, updated_at) "
            + "VALUES ({0}, {1}, {2}, 'Heineken 33 cl', 900, 0, 0, '2026-12-17 00:00:00', '2026-12-17 00:00:00')",
            Text(productId), Text(storeId), Text(category));
        foreach (var (url, order) in new[] { ("https://192.168.1.20:5046/uploads/products/a.jpg", 0), ("/uploads/products/b.jpg", 1) })
        {
            await _db.Database.ExecuteSqlRawAsync(
                "INSERT INTO product_photos (id, product_id, url, sort_order, created_at, updated_at) "
                + "VALUES ({0}, {1}, {2}, {3}, '2026-12-17 00:00:00', '2026-12-17 00:00:00')",
                Text(Guid.NewGuid()), Text(productId), url, order);
        }

        _db.ChangeTracker.Clear();

        await _db.Database.MigrateAsync();

        var saved = await _db.Stores.Include(s => s.Documents).SingleAsync();
        Assert.Equal("/uploads/stores/logo.jpg", saved.LogoUrl);
        Assert.Equal("/uploads/stores/facade.jpg", saved.FacadePhotoUrl);
        Assert.Equal("/api/v1/files/private/rccm.pdf", saved.Documents.Single().FileUrl);
        Assert.Equal(CityConfiguration.DoualaId, (await _db.Set<StoreCity>().SingleAsync(c => c.StoreId == saved.Id)).CityId); // ville recopiée
        Assert.Equal(
            ["/uploads/products/a.jpg", "/uploads/products/b.jpg"],
            await _db.Set<ProductPhoto>().OrderBy(p => p.SortOrder).Select(p => p.Url).ToListAsync());
    }

    [Fact]
    public async Task User_city_column_is_added_without_rebuilding_the_users_table()
    {
        await _db.Database.MigrateAsync();

        await using var command = _connection.CreateCommand();
        command.CommandText = "SELECT \"table\", \"to\", on_delete FROM pragma_foreign_key_list('users')";
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal(("cities", "id", "RESTRICT"), (reader.GetString(0), reader.GetString(1), reader.GetString(2)));
    }

    /// <summary>Format des Guid enregistrés par EF Core sur SQLite (texte en majuscules).</summary>
    private static string Text(Guid id) => id.ToString().ToUpperInvariant();
}
