using Microsoft.Extensions.Options;
using Refit;
using shared.shippingVin.light.Api;

namespace admin.shippingVin.light.Api;

/// <summary>Section « Api » : adresse de l'API BOIT EXPRESS, différente par environnement (appsettings.{Environnement}.json).</summary>
public sealed class ApiOptions
{
    public const string SectionName = "Api";

    public string BaseUrl { get; set; } = string.Empty;
}

/// <summary>
/// Connexions HTTP vers l'API. Un seul gestionnaire réseau partagé (pool de connexions) ;
/// chaque circuit Blazor (= un onglet admin) crée ses propres HttpClient, avec ou sans jeton.
/// </summary>
/// <remarks>
/// IHttpClientFactory n'est pas utilisé exprès : ses DelegatingHandler vivent hors du circuit et ne verraient pas
/// la session de l'admin (stockée dans le navigateur, propre à chaque onglet).
/// </remarks>
public sealed class ApiHttp : IDisposable
{
    private readonly HttpMessageHandler _network;
    private readonly Uri _baseAddress;

    public ApiHttp(IOptions<ApiOptions> options)
        : this(options, new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
    }

    /// <summary>Tests : réseau simulé.</summary>
    internal ApiHttp(IOptions<ApiOptions> options, HttpMessageHandler network)
    {
        _network = network;
        _baseAddress = new Uri(options.Value.BaseUrl);
    }

    public RefitSettings RefitSettings { get; } = ApiClientDefaults.CreateRefitSettings();

    /// <summary>Client Refit sans jeton (connexion, rafraîchissement, déconnexion).</summary>
    public T CreateAnonymous<T>() => RestService.ForGenerated<T>(CreateClient(handler: null), RefitSettings);

    /// <summary>Client Refit qui ajoute le jeton de l'admin et le rafraîchit avant expiration.</summary>
    public T CreateAuthenticated<T>(DelegatingHandler authHandler) => RestService.ForGenerated<T>(CreateClient(authHandler), RefitSettings);

    private HttpClient CreateClient(DelegatingHandler? handler)
    {
        HttpMessageHandler pipeline = _network;
        if (handler is not null)
        {
            handler.InnerHandler = _network;
            pipeline = handler;
        }

        // disposeHandler: false — le gestionnaire réseau est partagé et vit autant que l'application.
        return new HttpClient(pipeline, disposeHandler: false) { BaseAddress = _baseAddress, Timeout = TimeSpan.FromSeconds(30) };
    }

    public void Dispose() => _network.Dispose();
}
