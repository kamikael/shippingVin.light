using api.shippingVin.light.Controllers;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Stores;

/// <summary>Écran A2 : tableau des magasins et décisions de l'admin, sur une vraie base (SQLite en mémoire).</summary>
public sealed class AdminStoresTests : IDisposable
{
    private static readonly Guid Douala = Guid.Parse("0193b6a0-0000-7000-8000-0000000000c1");

    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;
    private readonly RecordingNotifier _notifier = new();

    public AdminStoresTests()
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

    private AdminStoresController Controller() => new(_db, TimeProvider.System, _notifier);

    [Fact]
    public async Task Counts_follow_city_and_search_but_not_the_status_filter()
    {
        var yaounde = await _db.Cities.Where(c => c.Id != Douala).Select(c => c.Id).FirstAsync();
        await SeedStoreAsync("Cave Akwa", StoreStatus.Active);
        await SeedStoreAsync("Cave Bonapriso", StoreStatus.Pending);
        await SeedStoreAsync("Dépôt Ndokoti", StoreStatus.Suspended);
        await SeedStoreAsync("Bodega refusée", StoreStatus.Rejected);
        await SeedStoreAsync("Cave Bastos", StoreStatus.Pending, yaounde);

        var all = await AdminStoreQueries.ListAsync(_db, StoreStatus.Pending, null, null, 1, 20, default);
        Assert.Equal(new AdminStoreCounts(All: 5, Pending: 2, Active: 1, Suspended: 1), all.Counts);
        Assert.Equal(2, all.Page.TotalCount);
        Assert.All(all.Page.Items, s => Assert.Equal(StoreStatus.Pending, s.Status));

        var douala = await AdminStoreQueries.ListAsync(_db, null, Douala, null, 1, 20, default);
        Assert.Equal(new AdminStoreCounts(All: 4, Pending: 1, Active: 1, Suspended: 1), douala.Counts);

        var search = await AdminStoreQueries.ListAsync(_db, null, null, "cave", 1, 20, default);
        Assert.Equal(3, search.Counts.All);
        Assert.Equal(["Cave Bastos", "Cave Bonapriso", "Cave Akwa"], search.Page.Items.Select(s => s.Name));
    }

    [Fact]
    public async Task List_shows_pending_first_with_products_count()
    {
        var active = await SeedStoreAsync("Cave du Plateau", StoreStatus.Active);
        await SeedStoreAsync("La Bodega", StoreStatus.Pending);
        var category = await _db.Categories.Select(c => c.Id).FirstAsync();
        _db.Products.AddRange(
            new api.shippingVin.light.Products.Product { StoreId = active.Id, CategoryId = category, Name = "A", Price = 1000 },
            new api.shippingVin.light.Products.Product { StoreId = active.Id, CategoryId = category, Name = "B", Price = 1000 });
        await _db.SaveChangesAsync();

        var page = (await AdminStoreQueries.ListAsync(_db, null, null, null, 1, 20, default)).Page;

        Assert.Equal("La Bodega", page.Items[0].Name);
        Assert.Equal(2, page.Items.Single(s => s.Name == "Cave du Plateau").ProductsCount);
        Assert.Null(page.Items[0].OrdersLast30Days);
    }

    [Fact]
    public async Task Approved_store_is_immediately_visible_to_customers_of_its_city()
    {
        var store = await SeedStoreAsync("La Bodega", StoreStatus.Pending, withDocuments: true);
        Assert.False(await VisibleInDoualaAsync(store.Id));

        var result = await Controller().Approve(store.Id, default);

        Assert.Equal(StoreStatus.Active, result.Store.Status);
        Assert.True(await VisibleInDoualaAsync(store.Id));
        Assert.Equal([(store.Id, StoreDecision.Approved)], _notifier.Calls);
    }

    [Fact]
    public async Task Suspended_store_disappears_and_reactivated_store_comes_back()
    {
        var store = await SeedStoreAsync("Cave Akwa", StoreStatus.Active);

        await Controller().Suspend(store.Id, default);
        Assert.False(await VisibleInDoualaAsync(store.Id));

        await Controller().Reactivate(store.Id, default);
        Assert.True(await VisibleInDoualaAsync(store.Id));
        Assert.Equal([StoreDecision.Suspended, StoreDecision.Reactivated], _notifier.Calls.Select(c => c.Decision));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejection_without_reason_is_refused(string reason) =>
        Assert.False(new RejectStoreRequestValidator().Validate(new RejectStoreRequest(reason)).IsValid);

    [Fact]
    public async Task Rejection_keeps_the_reason_for_the_store()
    {
        var store = await SeedStoreAsync("La Bodega", StoreStatus.Pending);

        var result = await Controller().Reject(store.Id, new RejectStoreRequest($"  {StoreRejectionReasons.MissingLicense}  "), default);

        Assert.Equal(StoreStatus.Rejected, result.Store.Status);
        Assert.Equal(StoreRejectionReasons.MissingLicense, result.Store.RejectionReason);
        Assert.Equal(StoreDecision.Rejected, _notifier.Calls.Single().Decision);
    }

    private Task<bool> VisibleInDoualaAsync(Guid storeId) =>
        _db.Stores.AsNoTracking().VisibleToPublic().SellingIn(Douala).AnyAsync(s => s.Id == storeId);

    private async Task<Store> SeedStoreAsync(string name, StoreStatus status, Guid? cityId = null, bool withDocuments = false)
    {
        var store = new Store
        {
            Owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" },
            Name = name,
            PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999),
            Address = "Akwa, Douala",
            Cities = [new StoreCity { CityId = cityId ?? Douala }],
            Status = status,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        if (withDocuments)
        {
            store.Documents =
            [
                new StoreDocument { Type = StoreDocumentType.TradeRegister, FileUrl = "/api/v1/files/private/a.pdf" },
                new StoreDocument { Type = StoreDocumentType.AlcoholLicense, FileUrl = "/api/v1/files/private/b.pdf" },
            ];
        }

        _db.Stores.Add(store);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return store;
    }

    private sealed class RecordingNotifier : IStoreDecisionNotifier
    {
        public List<(Guid StoreId, StoreDecision Decision)> Calls { get; } = [];

        public Task NotifyAsync(Store store, StoreDecision decision, CancellationToken cancellationToken)
        {
            Calls.Add((store.Id, decision));
            return Task.CompletedTask;
        }
    }
}
