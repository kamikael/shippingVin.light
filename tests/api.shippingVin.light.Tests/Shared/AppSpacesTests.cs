using System.Text;
using System.Text.Json;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Shared;

/// <summary>Choix du Shell mobile selon le rôle du JWT.</summary>
public sealed class AppSpacesTests
{
    [Theory]
    [InlineData(new[] { UserRole.Client }, AppSpace.Client)]
    [InlineData(new[] { UserRole.Driver }, AppSpace.Driver)]
    [InlineData(new[] { UserRole.Store }, AppSpace.Store)]
    [InlineData(new[] { UserRole.Admin }, AppSpace.None)]
    [InlineData(new UserRole[0], AppSpace.None)]
    [InlineData(new[] { UserRole.Client, UserRole.Driver }, AppSpace.Driver)]
    [InlineData(new[] { UserRole.Client, UserRole.Store }, AppSpace.Store)]
    public void Space_follows_the_role(UserRole[] roles, AppSpace expected) =>
        Assert.Equal(expected, AppSpaces.For(roles));

    [Fact]
    public void Roles_are_read_from_the_jwt()
    {
        Assert.Equal([UserRole.Driver], JwtClaims.Roles(Jwt("Driver")));
        Assert.Equal([UserRole.Client, UserRole.Store], JwtClaims.Roles(Jwt("Client", "Store")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pas-un-jwt")]
    [InlineData("a.%%%.c")]
    public void Unreadable_jwt_has_no_role(string? jwt) => Assert.Empty(JwtClaims.Roles(jwt));

    [Fact]
    public void Unknown_role_is_ignored() => Assert.Equal([UserRole.Client], JwtClaims.Roles(Jwt("Client", "Superviseur")));

    private static string Jwt(params string[] roles)
    {
        var payload = new Dictionary<string, object> { ["sub"] = Guid.NewGuid().ToString() };
        payload["role"] = roles.Length == 1 ? roles[0] : roles;
        return $"{Encode("{\"alg\":\"none\"}")}.{Encode(JsonSerializer.Serialize(payload))}.sig";
    }

    private static string Encode(string json) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes(json)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
