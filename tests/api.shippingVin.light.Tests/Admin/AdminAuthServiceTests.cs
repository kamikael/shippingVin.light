using System.Net;
using System.Text;
using System.Text.Json;
using admin.shippingVin.light.Api;
using admin.shippingVin.light.Auth;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Auth;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Admin;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Admin;

/// <summary>Critères : un compte non admin n'entre pas ; un jeton expiré est rafraîchi sans déconnecter l'admin.</summary>
public sealed class AdminAuthServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 14, 10, 0, 0, DateTimeKind.Utc);

    private readonly FakeApi _api = new();
    private readonly MemorySessionStorage _storage = new();
    private readonly JwtAuthenticationStateProvider _authState;
    private readonly AdminAuthService _auth;
    private readonly ApiHttp _http;

    public AdminAuthServiceTests()
    {
        var time = new FixedTime(Now);
        var store = new SessionStore(_storage);
        _authState = new JwtAuthenticationStateProvider(store, time);
        _http = new ApiHttp(Options.Create(new ApiOptions { BaseUrl = "https://api.test" }), _api);
        _auth = new AdminAuthService(_http, store, _authState, time, NullLogger<AdminAuthService>.Instance);
    }

    [Theory]
    [InlineData(UserRole.Store)]
    [InlineData(UserRole.Client)]
    [InlineData(UserRole.Driver)]
    public async Task Non_admin_account_cannot_sign_in(UserRole role)
    {
        _api.Respond(ApiRoutes.Auth.Login, () => Json(AuthResponseFor("access-1", Now.AddMinutes(15), "refresh-1", role)));
        _api.Respond(ApiRoutes.Auth.Logout, () => new HttpResponseMessage(HttpStatusCode.NoContent));

        var outcome = await _auth.LoginAsync("gerant@cave.cm", "Secret123!");

        Assert.Equal(LoginOutcome.NotAdmin, outcome);
        Assert.Null(_storage.Session);
        Assert.Equal(1, _api.Calls(ApiRoutes.Auth.Logout)); // son refresh token est révoqué
        Assert.False((await _authState.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
    }

    [Fact]
    public async Task Admin_signs_in()
    {
        _api.Respond(ApiRoutes.Auth.Login, () => Json(AuthResponseFor("access-1", Now.AddMinutes(15), "refresh-1", UserRole.Admin)));

        var outcome = await _auth.LoginAsync("admin@boitexpress.cm", "Secret123!");

        Assert.Equal(LoginOutcome.Success, outcome);
        var user = (await _authState.GetAuthenticationStateAsync()).User;
        Assert.True(user.IsInRole("Admin"));
        Assert.Equal("Admin Test", user.Identity!.Name);
    }

    [Fact]
    public async Task Expired_access_token_is_refreshed_without_signing_out()
    {
        _storage.Session = new AdminSession(Jwt("Admin"), Now.AddMinutes(-5), "refresh-1", Now.AddDays(20));
        _api.Respond(ApiRoutes.Auth.Refresh, () => Json(AuthResponseFor("access-2", Now.AddMinutes(15), "refresh-2", UserRole.Admin)));
        _api.Respond(ApiRoutes.Admin.PendingCounts, () => Json(new PendingCountsResponse(2, 0)));

        // Un appel API normal avec un jeton expiré…
        var adminApi = _http.CreateAuthenticated<IAdminApi>(new AuthTokenHandler(_auth));
        var counts = await adminApi.GetPendingCountsAsync();

        // … réussit avec le nouveau jeton, et l'admin reste connecté.
        Assert.Equal(2, counts.Stores);
        Assert.EndsWith(".access-2", _api.LastAuthorization(ApiRoutes.Admin.PendingCounts));
        Assert.StartsWith("Bearer ", _api.LastAuthorization(ApiRoutes.Admin.PendingCounts));
        Assert.Equal("refresh-2", _storage.Session!.RefreshToken);
        Assert.True((await _authState.GetAuthenticationStateAsync()).User.IsInRole("Admin"));
        Assert.Equal(SignOutReason.None, _auth.LastSignOutReason);
    }

    [Fact]
    public async Task Simultaneous_calls_refresh_only_once()
    {
        // Le refresh token est à usage unique : deux rafraîchissements en parallèle révoqueraient la session.
        _storage.Session = new AdminSession(Jwt("Admin"), Now.AddMinutes(-5), "refresh-1", Now.AddDays(20));
        _api.Respond(ApiRoutes.Auth.Refresh, () =>
        {
            Thread.Sleep(50);
            return Json(AuthResponseFor("access-2", Now.AddMinutes(15), "refresh-2", UserRole.Admin));
        });

        var tokens = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => _auth.GetAccessTokenAsync()));

        Assert.All(tokens, t => Assert.EndsWith(".access-2", t));
        Assert.Equal(1, _api.Calls(ApiRoutes.Auth.Refresh));
    }

    [Fact]
    public async Task Valid_access_token_is_not_refreshed()
    {
        var token = Jwt("Admin");
        _storage.Session = new AdminSession(token, Now.AddMinutes(10), "refresh-1", Now.AddDays(20));

        Assert.Equal(token, await _auth.GetAccessTokenAsync());
        Assert.Equal(0, _api.Calls(ApiRoutes.Auth.Refresh));
    }

    [Fact]
    public async Task Revoked_refresh_token_ends_the_session()
    {
        _storage.Session = new AdminSession(Jwt("Admin"), Now.AddMinutes(-5), "refresh-1", Now.AddDays(20));
        _api.Respond(ApiRoutes.Auth.Refresh, () => new HttpResponseMessage(HttpStatusCode.Unauthorized)
        {
            Content = new StringContent("""{"title":"Votre session a expiré. Reconnectez-vous.","status":401}""", Encoding.UTF8, "application/problem+json"),
        });

        Assert.Null(await _auth.GetAccessTokenAsync());
        Assert.Null(_storage.Session);
        Assert.Equal(SignOutReason.Expired, _auth.LastSignOutReason);
        Assert.False((await _authState.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
    }

    [Fact]
    public async Task Expired_refresh_token_means_signed_out()
    {
        _storage.Session = new AdminSession(Jwt("Admin"), Now.AddDays(-31), "refresh-1", Now.AddMinutes(-1));

        Assert.False((await _authState.GetAuthenticationStateAsync()).User.Identity!.IsAuthenticated);
    }

    [Fact]
    public void Jwt_roles_are_read_as_single_value_or_array()
    {
        Assert.True(JwtClaims.ToPrincipal(Jwt("Admin")).IsInRole("Admin"));
        Assert.True(JwtClaims.ToPrincipal(Jwt("Admin", "Store")).IsInRole("Store"));
        Assert.False(JwtClaims.ToPrincipal(Jwt("Client")).IsInRole("Admin"));
    }

    // ---------- Aides ----------

    private static AuthResponse AuthResponseFor(string access, DateTime accessExpires, string refresh, UserRole role) => new(
        JwtWithSignature(access, role.ToString()),
        accessExpires,
        refresh,
        Now.AddDays(30),
        new UserProfileResponse(Guid.NewGuid(), "Admin Test", "admin@test.cm", null, null, [role], Now));

    /// <summary>JWT non signé (le back office ne vérifie pas la signature : c'est le rôle de l'API).</summary>
    private static string Jwt(params string[] roles) => JwtWithSignature("sig", roles);

    /// <summary>La « signature » sert d'étiquette pour reconnaître le jeton dans les assertions.</summary>
    private static string JwtWithSignature(string signature, params string[] roles)
    {
        var payload = new Dictionary<string, object>
        {
            ["sub"] = Guid.NewGuid().ToString(),
            ["name"] = "Admin Test",
            ["role"] = roles.Length == 1 ? roles[0] : roles,
        };
        return $"e30.{Base64Url(JsonSerializer.SerializeToUtf8Bytes(payload))}.{signature}";
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value, typeof(T), ApiJsonContext.Default), Encoding.UTF8, "application/json"),
    };

    private sealed class FixedTime(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow);
    }

    private sealed class MemorySessionStorage : ISessionStorage
    {
        public AdminSession? Session { get; set; }

        public ValueTask<AdminSession?> GetAsync() => ValueTask.FromResult(Session);

        public ValueTask SetAsync(AdminSession session)
        {
            Session = session;
            return ValueTask.CompletedTask;
        }

        public ValueTask DeleteAsync()
        {
            Session = null;
            return ValueTask.CompletedTask;
        }
    }

    /// <summary>API simulée : une réponse par route, compte les appels et garde l'en-tête Authorization reçu.</summary>
    private sealed class FakeApi : HttpMessageHandler
    {
        private readonly Dictionary<string, Func<HttpResponseMessage>> _responses = [];
        private readonly List<(string Path, string? Authorization)> _calls = [];
        private readonly Lock _lock = new();

        public void Respond(string route, Func<HttpResponseMessage> response) => _responses["/" + route] = response;

        public int Calls(string route)
        {
            lock (_lock)
            {
                return _calls.Count(c => c.Path == "/" + route);
            }
        }

        public string? LastAuthorization(string route)
        {
            lock (_lock)
            {
                return _calls.Last(c => c.Path == "/" + route).Authorization;
            }
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            lock (_lock)
            {
                _calls.Add((path, request.Headers.Authorization?.ToString()));
            }

            var response = _responses.TryGetValue(path, out var respond)
                ? respond()
                : new HttpResponseMessage(HttpStatusCode.NotFound);
            response.RequestMessage = request; // comme le vrai réseau
            return Task.FromResult(response);
        }
    }
}
