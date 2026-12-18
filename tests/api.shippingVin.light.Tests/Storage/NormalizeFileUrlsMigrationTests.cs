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
        var store = new Store
        {
            OwnerId = owner.Id,
            Name = "Cave Akwa",
            PhoneNumber = "+237670000099",
            Address = "Akwa",
            CityId = CityConfiguration.DoualaId,
            Status = StoreStatus.Pending,
            LogoUrl = "http://10.0.2.2:5046/uploads/stores/logo.jpg",
            FacadePhotoUrl = "/uploads/stores/facade.jpg",
            Documents = [new StoreDocument { Type = StoreDocumentType.TradeRegister, FileUrl = "http://localhost:5046/api/v1/files/private/rccm.pdf" }],
        };
        var product = new Product
        {
            StoreId = store.Id,
            CategoryId = await _db.Categories.Select(c => c.Id).FirstAsync(),
            Name = "Heineken 33 cl",
            Price = 900,
            Photos =
            [
                new ProductPhoto { Url = "https://192.168.1.20:5046/uploads/products/a.jpg", SortOrder = 0 },
                new ProductPhoto { Url = "/uploads/products/b.jpg", SortOrder = 1 },
            ],
        };
        _db.Users.Add(owner);
        _db.Stores.Add(store);
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        await _db.Database.MigrateAsync();

        var saved = await _db.Stores.Include(s => s.Documents).SingleAsync();
        Assert.Equal("/uploads/stores/logo.jpg", saved.LogoUrl);
        Assert.Equal("/uploads/stores/facade.jpg", saved.FacadePhotoUrl);
        Assert.Equal("/api/v1/files/private/rccm.pdf", saved.Documents.Single().FileUrl);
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
}
