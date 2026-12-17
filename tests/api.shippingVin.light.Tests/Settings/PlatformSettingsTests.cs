using api.shippingVin.light.Controllers;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Settings;

/// <summary>Écran A6 : paramètres de la plateforme et catégories, sur une vraie base (SQLite en mémoire).</summary>
public sealed class PlatformSettingsTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());
    private readonly SettingsService _settings;

    public PlatformSettingsTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        SqliteFunctionsInterceptor.Register(_connection);
        _db = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(_connection)
            .UseSnakeCaseNamingConvention()
            .Options);
        _db.Database.Migrate();
        _settings = new SettingsService(_db, _cache);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _db.Dispose();
        _connection.Dispose();
    }

    private ReferenceDataController PublicApi() => new(_db, _settings);

    [Fact]
    public async Task Disabling_orange_money_removes_it_from_the_app_payment_screen_immediately()
    {
        var before = await PublicApi().GetPaymentMethods(default);
        Assert.Contains(before, m => m.Method == PaymentMethod.OrangeMoney);

        var admin = await SeedAdminAsync();
        var current = await _settings.GetAsync(); // met les paramètres en cache
        await _settings.UpdateAsync(Request(current) with { OrangeMoneyEnabled = false }, admin.Id);

        var after = await PublicApi().GetPaymentMethods(default);
        Assert.Equal([PaymentMethod.MtnMobileMoney, PaymentMethod.CashOnDelivery], after.Select(m => m.Method));
    }

    [Fact]
    public async Task Update_records_who_changed_the_settings()
    {
        var admin = await SeedAdminAsync("Awa Ndiaye");
        var current = await _settings.GetAsync();

        var updated = await _settings.UpdateAsync(Request(current) with { CommissionPercent = 12.5m }, admin.Id);

        Assert.Equal(12.5m, updated.CommissionPercent);
        Assert.Equal("Awa Ndiaye", updated.UpdatedByName);
    }

    [Theory]
    [InlineData(150, false)]
    [InlineData(-1, false)]
    [InlineData(10.555, false)]
    [InlineData(100, true)]
    [InlineData(12.5, true)]
    public async Task Commission_must_be_a_percentage(decimal commission, bool valid)
    {
        var request = Request(await _settings.GetAsync()) with { CommissionPercent = commission };

        var result = new UpdatePlatformSettingsRequestValidator().Validate(request);

        Assert.Equal(valid, result.IsValid);
        if (!valid)
        {
            Assert.Contains(result.Errors, e => e.PropertyName == nameof(UpdatePlatformSettingsRequest.CommissionPercent));
        }
    }

    [Fact]
    public async Task At_least_one_payment_method_stays_enabled()
    {
        var request = Request(await _settings.GetAsync()) with
        {
            MtnMobileMoneyEnabled = false, OrangeMoneyEnabled = false, CashOnDeliveryEnabled = false,
        };

        Assert.False(new UpdatePlatformSettingsRequestValidator().Validate(request).IsValid);
    }

    [Fact]
    public async Task Categories_are_reordered_and_shown_in_that_order_to_customers()
    {
        var admin = new AdminReferenceDataController(_db, _settings);
        var ids = (await admin.GetCategories(default)).Select(c => c.Id).Reverse().ToList();

        await admin.ReorderCategories(new ReorderCategoriesRequest(ids), default);

        var publicOrder = (await PublicApi().GetCategories(default)).Select(c => c.Id).ToList();
        Assert.Equal(ids.Where(publicOrder.Contains), publicOrder);
    }

    [Fact]
    public async Task Reorder_must_list_every_category_once()
    {
        var admin = new AdminReferenceDataController(_db, _settings);
        var ids = (await admin.GetCategories(default)).Select(c => c.Id).ToList();

        await Assert.ThrowsAsync<FluentValidation.ValidationException>(() =>
            admin.ReorderCategories(new ReorderCategoriesRequest(ids.Skip(1).ToList()), default));
    }

    private static UpdatePlatformSettingsRequest Request(PlatformSettingsResponse s) => new(
        s.CommissionPercent, s.MinimumAge, s.StoreAcceptanceTimeoutMinutes, s.DriverSearchTimeoutMinutes,
        s.MtnMobileMoneyEnabled, s.OrangeMoneyEnabled, s.CashOnDeliveryEnabled);

    private async Task<AppUser> SeedAdminAsync(string name = "Admin")
    {
        var admin = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = name };
        _db.Users.Add(admin);
        await _db.SaveChangesAsync();
        return admin;
    }
}
