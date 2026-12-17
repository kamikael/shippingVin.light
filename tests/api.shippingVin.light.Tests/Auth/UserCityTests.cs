using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Auth;

/// <summary>Écran 04 : ville enregistrée sur le compte et renvoyée dans le profil (SQLite en mémoire, migrations réelles).</summary>
public sealed class UserCityTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly SqliteAppDbContext _db;

    public UserCityTests()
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
    public async Task Profile_has_no_city_until_one_is_chosen()
    {
        var user = await SeedUserAsync(cityId: null);

        await _db.LoadCityAsync(user);
        var profile = user.ToProfile(["Client"]);

        Assert.Null(profile.CityId);
        Assert.Null(profile.CityName);
        Assert.Equal([UserRole.Client], profile.Roles);
    }

    [Fact]
    public async Task Chosen_city_is_saved_and_returned_by_name()
    {
        var city = await _db.Cities.OrderBy(c => c.Name).FirstAsync();
        var id = (await SeedUserAsync(city.Id)).Id;
        _db.ChangeTracker.Clear();

        var user = await _db.Users.SingleAsync(u => u.Id == id);
        await _db.LoadCityAsync(user);
        var profile = user.ToProfile(["Client"]);

        Assert.Equal(city.Id, profile.CityId);
        Assert.Equal(city.Name, profile.CityName);
    }

    [Fact]
    public async Task City_chosen_by_a_client_cannot_be_deleted()
    {
        var city = await _db.Cities.FirstAsync();
        await SeedUserAsync(city.Id);
        _db.ChangeTracker.Clear();

        _db.Cities.Remove(await _db.Cities.SingleAsync(c => c.Id == city.Id));

        await Assert.ThrowsAsync<DbUpdateException>(() => _db.SaveChangesAsync());
    }

    private async Task<AppUser> SeedUserAsync(Guid? cityId)
    {
        var user = new AppUser
        {
            Id = Guid.NewGuid(),
            UserName = $"client-{Guid.NewGuid():N}",
            Email = "aicha@test.cm",
            PhoneNumber = "+237677458912",
            FullName = "Aïcha Ngono",
            CityId = cityId,
            SecurityStamp = Guid.NewGuid().ToString(),
        };
        _db.Users.Add(user);
        await _db.SaveChangesAsync();
        return user;
    }
}
