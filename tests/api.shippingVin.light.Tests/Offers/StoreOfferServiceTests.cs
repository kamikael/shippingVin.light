using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Offers;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Offers;

/// <summary>Offres de la semaine des magasins, sur une base SQLite créée par les migrations.</summary>
public sealed class StoreOfferServiceTests : IDisposable
{
    /// <summary>22 décembre 2026, 18 h à Douala (UTC+1).</summary>
    private static readonly DateTimeOffset Evening = new(2026, 12, 22, 17, 0, 0, TimeSpan.Zero);

    private static readonly DateOnly Dec22 = new(2026, 12, 22);

    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;

    public StoreOfferServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _db = NewContext();
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task Saving_again_replaces_the_store_offer()
    {
        var store = await SeedStoreAsync("Cave du Plateau");

        await Service().SaveMineAsync(store.OwnerId, new(" -15 % sur les champagnes ", "  ", Dec22.AddDays(9)), default);
        var mine = await Service().SaveMineAsync(store.OwnerId, new("2 packs achetés, 1 offert", "Sur la Castel 65 cl", Dec22.AddDays(3)), default);

        Assert.True(mine.HasOffer);
        Assert.True(mine.IsRunning);
        Assert.Equal("2 packs achetés, 1 offert", mine.Title);
        Assert.Equal(Dec22, mine.Today);
        Assert.Equal(Dec22.AddDays(StoreOfferRules.MaxDays - 1), mine.MaxEndsOn);
        Assert.Equal(1, await _db.StoreOffers.CountAsync());
    }

    [Fact]
    public async Task Title_and_blank_details_are_trimmed()
    {
        var store = await SeedStoreAsync("Cave Akwa");

        var mine = await Service().SaveMineAsync(store.OwnerId, new(" -15 % sur les champagnes ", "  ", Dec22), default);

        Assert.Equal("-15 % sur les champagnes", mine.Title);
        Assert.Null(mine.Details);
    }

    [Theory]
    [InlineData(-1, "offer_end_in_past")]
    [InlineData(StoreOfferRules.MaxDays, "offer_too_long")]
    public async Task End_date_must_be_within_the_allowed_period(int daysFromToday, string code)
    {
        var store = await SeedStoreAsync("Cave Bonapriso");

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().SaveMineAsync(store.OwnerId, new("Promo", null, Dec22.AddDays(daysFromToday)), default));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal(code, error.Code);
    }

    [Fact]
    public async Task Last_allowed_day_is_accepted()
    {
        var store = await SeedStoreAsync("Cave Deido");

        var mine = await Service().SaveMineAsync(store.OwnerId, new("Promo", null, StoreOfferRules.MaxEndsOn(Dec22)), default);

        Assert.True(mine.IsRunning);
    }

    [Fact]
    public async Task Deleting_removes_the_offer()
    {
        var store = await SeedStoreAsync("Cave Bali");
        await Service().SaveMineAsync(store.OwnerId, new("Promo", null, Dec22.AddDays(2)), default);

        var mine = await Service().DeleteMineAsync(store.OwnerId, default);

        Assert.False(mine.HasOffer);
        Assert.False(await _db.StoreOffers.AnyAsync());
    }

    [Fact]
    public async Task Home_shows_running_offers_of_visible_stores_of_the_city_ending_soonest_first()
    {
        var later = await SeedStoreAsync("Cave Akwa");
        var soon = await SeedStoreAsync("Bière Express");
        var pending = await SeedStoreAsync("Cave en attente", StoreStatus.Pending);
        var yaounde = await SeedStoreAsync("Cave Bastos", city: CityConfiguration.YaoundeId);
        var ended = await SeedStoreAsync("Cave Deido");

        await AddOfferAsync(later, "-15 % sur les champagnes", Dec22.AddDays(9));
        await AddOfferAsync(soon, "Castel à 600 F", Dec22);
        await AddOfferAsync(pending, "Invisible", Dec22.AddDays(3));
        await AddOfferAsync(yaounde, "Autre ville", Dec22.AddDays(3));
        await AddOfferAsync(ended, "Terminée", Dec22.AddDays(-1));

        var cards = await Service().ListForCityAsync(CityConfiguration.DoualaId, default);

        Assert.Equal(["Castel à 600 F", "-15 % sur les champagnes"], cards.Select(c => c.Title));
        Assert.Equal(["Dernier jour aujourd'hui", "Jusqu'au 31 décembre"], cards.Select(c => c.EndsText));
        Assert.Equal(soon.Id, cards[0].StoreId);
        Assert.Equal("Bière Express", cards[0].StoreName);
    }

    [Fact]
    public async Task Offer_ends_at_midnight_Douala_time_not_server_time()
    {
        var store = await SeedStoreAsync("Cave Akwa");
        await AddOfferAsync(store, "Dernier soir", Dec22);

        // 23 h 30 UTC = 0 h 30 le 23 décembre à Douala : l'offre est finie.
        var afterMidnight = new DateTimeOffset(2026, 12, 22, 23, 30, 0, TimeSpan.Zero);

        Assert.Single(await Service().ListForCityAsync(CityConfiguration.DoualaId, default));
        Assert.Empty(await Service(afterMidnight).ListForCityAsync(CityConfiguration.DoualaId, default));
        Assert.False((await Service(afterMidnight).GetMineAsync(store.OwnerId, default)).IsRunning);
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("-15 % sur les champagnes", true)]
    public void Title_is_required(string title, bool valid) =>
        Assert.Equal(valid, new SaveStoreOfferRequestValidator().Validate(new SaveStoreOfferRequest(title, null, Dec22)).IsValid);

    [Fact]
    public void Too_long_texts_are_refused()
    {
        var validator = new SaveStoreOfferRequestValidator();
        Assert.False(validator.Validate(new SaveStoreOfferRequest(new string('a', StoreOfferRules.TitleMaxLength + 1), null, Dec22)).IsValid);
        Assert.False(validator.Validate(new SaveStoreOfferRequest("Promo", new string('a', StoreOfferRules.DetailsMaxLength + 1), Dec22)).IsValid);
    }

    [Theory]
    [InlineData(0, "Dernier jour aujourd'hui")]
    [InlineData(1, "Jusqu'à demain")]
    [InlineData(9, "Jusqu'au 31 décembre")]
    [InlineData(10, "Jusqu'au 1er janvier")]
    public void Ends_text_reads_naturally(int days, string expected) =>
        Assert.Equal(expected, StoreOfferRules.EndsText(Dec22.AddDays(days), Dec22));

    private StoreOfferService Service(DateTimeOffset? now = null) => new(NewContext(), new FixedTime(now ?? Evening));

    private SqliteAppDbContext NewContext() => new(new DbContextOptionsBuilder<SqliteAppDbContext>()
        .UseSqlite(_connection)
        .UseSnakeCaseNamingConvention()
        .Options);

    private async Task<Store> SeedStoreAsync(string name, StoreStatus status = StoreStatus.Active, Guid? city = null)
    {
        var owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" };
        var store = new Store
        {
            Owner = owner,
            Name = name,
            PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999),
            Address = "Akwa, Douala",
            CityId = city ?? CityConfiguration.DoualaId,
            Status = status,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        _db.Stores.Add(store);
        await _db.SaveChangesAsync();
        return store;
    }

    private async Task AddOfferAsync(Store store, string title, DateOnly endsOn)
    {
        _db.StoreOffers.Add(new StoreOffer { StoreId = store.Id, Title = title, EndsOn = endsOn });
        await _db.SaveChangesAsync();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
