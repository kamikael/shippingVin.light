using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace api.shippingVin.light.Tests.Auth;

/// <summary>
/// Connexion persistante : connecté une fois, l'utilisateur le reste (session prolongée à chaque usage, réponse perdue
/// rattrapée) ; une vraie réutilisation d'un ancien jeton coupe toujours toutes les sessions.
/// </summary>
public sealed class TokenServiceTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _services;
    private readonly MovingTime _time = new(Start);

    public TokenServiceTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        SqliteFunctionsInterceptor.Register(_connection);
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(_connection).UseSnakeCaseNamingConvention().Options;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<AppDbContext>(_ => new SqliteAppDbContext(options));
        services.AddIdentityCore<AppUser>().AddRoles<AppRole>().AddEntityFrameworkStores<AppDbContext>();
        services.AddSingleton<TimeProvider>(_time);
        services.AddSingleton(Options.Create(new JwtOptions { SigningKey = new string('k', 48) }));
        services.AddScoped<TokenService>();
        _services = services.BuildServiceProvider();

        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task The_session_lasts_a_year_and_each_use_extends_it()
    {
        var login = await IssueAsync();
        Assert.Equal(Start.UtcDateTime.AddDays(365), login.RefreshTokenExpiresAt);

        _time.Now = Start.AddDays(300);
        var refreshed = await RefreshAsync(login.RefreshToken);

        Assert.Equal(Start.UtcDateTime.AddDays(300 + 365), refreshed.RefreshTokenExpiresAt);
    }

    [Fact]
    public async Task A_lost_refresh_response_does_not_sign_the_user_out()
    {
        var login = await IssueAsync();
        await RefreshAsync(login.RefreshToken); // réponse perdue : l'app n'a jamais reçu ce nouveau jeton

        _time.Now = Start.AddHours(2);
        var again = await RefreshAsync(login.RefreshToken); // l'app réessaie avec l'ancien

        var next = await RefreshAsync(again.RefreshToken); // et la session continue normalement
        Assert.NotEqual(again.RefreshToken, next.RefreshToken);
    }

    [Fact]
    public async Task Reusing_an_old_token_after_the_new_one_was_used_revokes_every_session()
    {
        var login = await IssueAsync();
        var first = await RefreshAsync(login.RefreshToken);
        var second = await RefreshAsync(first.RefreshToken); // le nouveau jeton a servi : l'ancien est périmé

        var reuse = await Assert.ThrowsAsync<ApiException>(() => RefreshAsync(login.RefreshToken));
        var afterTheft = await Assert.ThrowsAsync<ApiException>(() => RefreshAsync(second.RefreshToken));

        Assert.Equal((401, "invalid_refresh_token"), (reuse.StatusCode, reuse.Code));
        Assert.Equal(401, afterTheft.StatusCode); // vol probable : toutes les sessions sont coupées
    }

    [Fact]
    public async Task Signing_out_ends_the_session_for_good()
    {
        var login = await IssueAsync();
        using (var scope = _services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<TokenService>().RevokeAsync(login.RefreshToken, default);
        }

        await Assert.ThrowsAsync<ApiException>(() => RefreshAsync(login.RefreshToken));
    }

    private async Task<shared.shippingVin.light.Contracts.Auth.AuthResponse> IssueAsync()
    {
        using var scope = _services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var user = new AppUser { UserName = "aicha", FullName = "Aïcha Ngono", PhoneNumber = "+237670000010" };
        Assert.True((await users.CreateAsync(user)).Succeeded);
        return await scope.ServiceProvider.GetRequiredService<TokenService>().IssueAsync(user, default);
    }

    private async Task<shared.shippingVin.light.Contracts.Auth.AuthResponse> RefreshAsync(string refreshToken)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<TokenService>().RefreshAsync(refreshToken, default);
    }

    private sealed class MovingTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
