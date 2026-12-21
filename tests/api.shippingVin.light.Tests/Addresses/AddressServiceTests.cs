using api.shippingVin.light.Addresses;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Addresses;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Addresses;

/// <summary>Adresses enregistrées sur une vraie base SQLite (migrations appliquées, index « une seule par défaut » compris).</summary>
public sealed class AddressServiceTests : IDisposable
{
    /// <summary>Akwa : dans la zone de Douala (centre 4,0511 ; 9,7679 ; rayon 25 km).</summary>
    private const double AkwaLat = 4.0469, AkwaLng = 9.7016;

    /// <summary>Centre de Yaoundé : à plus de 180 km de Douala.</summary>
    private const double YaoundeLat = 3.8480, YaoundeLng = 11.5021;

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"addresses-{Guid.NewGuid():N}.db");
    private readonly List<SqliteConnection> _connections = [];
    private readonly List<SqliteAppDbContext> _contexts = [];
    private readonly SqliteAppDbContext _db;

    public AddressServiceTests()
    {
        _db = NewContext();
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        _contexts.ForEach(c => c.Dispose());
        _connections.ForEach(c => c.Dispose());
        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    [Fact]
    public async Task First_address_becomes_the_default()
    {
        var client = await AddClientAsync();

        var created = await Service().CreateAsync(client.Id, Request("Maison", isDefault: false), default);

        Assert.True(created.IsDefault);
        Assert.Equal("Douala", created.CityName);
        Assert.Equal("Akwa, rue Joss — Immeuble bleu, 2e étage", created.Landmark);
    }

    [Fact]
    public async Task Choosing_another_default_replaces_the_previous_one()
    {
        var client = await AddClientAsync();
        var home = await Service().CreateAsync(client.Id, Request("Maison"), default);

        var office = await Service().CreateAsync(client.Id, Request("Bureau", isDefault: true), default);

        var list = await Service().ListAsync(client.Id, default);
        Assert.Equal([office.Id, home.Id], list.Select(a => a.Id));
        Assert.Equal([true, false], list.Select(a => a.IsDefault));
    }

    [Fact]
    public async Task Unchecking_default_on_the_default_address_is_ignored()
    {
        var client = await AddClientAsync();
        var home = await Service().CreateAsync(client.Id, Request("Maison"), default);

        var updated = await Service().UpdateAsync(client.Id, home.Id, Request("Maison bis", isDefault: false), default);

        Assert.True(updated.IsDefault);
        Assert.Equal("Maison bis", updated.Label);
    }

    [Fact]
    public async Task Deleting_the_default_promotes_the_most_recent_other()
    {
        var client = await AddClientAsync();
        var home = await Service().CreateAsync(client.Id, Request("Maison"), default);
        await Service().CreateAsync(client.Id, Request("Bureau"), default);
        var latest = await Service().CreateAsync(client.Id, Request("Parents"), default);

        await Service().DeleteAsync(client.Id, home.Id, default);

        var list = await Service().ListAsync(client.Id, default);
        Assert.Equal(2, list.Count);
        Assert.Equal(latest.Id, Assert.Single(list, a => a.IsDefault).Id);
    }

    [Fact]
    public async Task Address_without_position_is_accepted()
    {
        var client = await AddClientAsync();

        var created = await Service().CreateAsync(client.Id, Request("Bureau", lat: null, lng: null), default);

        Assert.False(created.HasPosition);
    }

    [Fact]
    public async Task Position_outside_the_city_zone_is_refused()
    {
        var client = await AddClientAsync();

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request("Maison", lat: YaoundeLat, lng: YaoundeLng), default));

        Assert.Equal(400, error.StatusCode);
        Assert.Equal("address_out_of_zone", error.Code);
    }

    [Fact]
    public async Task Inactive_city_is_refused()
    {
        var client = await AddClientAsync();
        var city = await _db.Cities.SingleAsync(c => c.Id == CityConfiguration.YaoundeId);
        city.Status = CityStatus.Inactive;
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request("Maison", city: CityConfiguration.YaoundeId, lat: null, lng: null), default));

        Assert.Equal("city_unavailable", error.Code);
    }

    [Fact]
    public async Task Address_count_is_limited()
    {
        var client = await AddClientAsync();
        for (var i = 0; i < AddressText.MaxPerClient; i++)
        {
            await Service().CreateAsync(client.Id, Request($"Adresse {i}"), default);
        }

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request("Une de trop"), default));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal("address_limit", error.Code);
    }

    [Fact]
    public async Task Another_clients_address_is_not_found()
    {
        var owner = await AddClientAsync();
        var stranger = await AddClientAsync();
        var home = await Service().CreateAsync(owner.Id, Request("Maison"), default);

        var update = await Assert.ThrowsAsync<ApiException>(() =>
            Service().UpdateAsync(stranger.Id, home.Id, Request("Piratée"), default));
        var delete = await Assert.ThrowsAsync<ApiException>(() =>
            Service().DeleteAsync(stranger.Id, home.Id, default));

        Assert.Equal(404, update.StatusCode);
        Assert.Equal(404, delete.StatusCode);
        Assert.Single(await Service().ListAsync(owner.Id, default));
        Assert.Empty(await Service().ListAsync(stranger.Id, default));
    }

    [Fact]
    public async Task Database_refuses_two_default_addresses()
    {
        var client = await AddClientAsync();
        await Service().CreateAsync(client.Id, Request("Maison"), default);

        var db = NewContext();
        db.ClientAddresses.Add(new ClientAddress
        {
            ClientId = client.Id, Label = "Doublon", CityId = CityConfiguration.DoualaId,
            District = "Akwa", Street = "rue Joss", IsDefault = true,
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    // ---------- Outils ----------

    private SqliteAppDbContext NewContext()
    {
        var connection = new SqliteConnection($"Data Source={_path};Default Timeout=30");
        connection.Open();
        _connections.Add(connection);
        var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(connection)
            .UseSnakeCaseNamingConvention()
            .Options);
        _contexts.Add(context);
        return context;
    }

    private AddressService Service() => new(NewContext());

    private async Task<AppUser> AddClientAsync()
    {
        var client = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Client", CityId = CityConfiguration.DoualaId };
        _db.Users.Add(client);
        await _db.SaveChangesAsync();
        return client;
    }

    private static SaveAddressRequest Request(
        string label,
        bool isDefault = false,
        Guid? city = null,
        double? lat = AkwaLat,
        double? lng = AkwaLng) =>
        new(label, city ?? CityConfiguration.DoualaId, "Akwa", "rue Joss", "Immeuble bleu, 2e étage", lat, lng, isDefault);
}
