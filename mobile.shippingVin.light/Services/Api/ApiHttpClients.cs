using mobile.shippingVin.light.Configuration;
using mobile.shippingVin.light.Services.Auth;
using Refit;
using shared.shippingVin.light.Api;

namespace mobile.shippingVin.light.Services.Api;

/// <summary>
/// Les deux connexions HTTP de l'app vers l'API (une seule instance pour toute l'app) :
/// - anonyme : connexion, inscription, rafraîchissement (réseau → API) ;
/// - authentifiée : tous les autres appels (réseau → JWT / 401 → API).
/// </summary>
public sealed class ApiHttpClients
{
    private readonly HttpClient _anonymous;
    private readonly HttpClient _authenticated;
    private readonly RefitSettings _settings = ApiClientDefaults.CreateRefitSettings();

    public ApiHttpClients(IConnectivityService connectivity, Func<AuthSession> session)
    {
        var baseAddress = new Uri(ApiConfiguration.BaseUrl);

        // HttpClientHandler = gestionnaire natif de la plateforme (AndroidMessageHandler, NSUrlSessionHandler).
        _anonymous = new HttpClient(new ConnectivityHandler(connectivity) { InnerHandler = new HttpClientHandler() })
        {
            BaseAddress = baseAddress,
            Timeout = ApiConfiguration.Timeout,
        };

        _authenticated = new HttpClient(new ConnectivityHandler(connectivity)
        {
            InnerHandler = new AuthHeaderHandler(session) { InnerHandler = new HttpClientHandler() },
        })
        {
            BaseAddress = baseAddress,
            Timeout = ApiConfiguration.Timeout,
        };
    }

    public T CreateAnonymous<T>() => RestService.ForGenerated<T>(_anonymous, _settings);

    public T CreateAuthenticated<T>() => RestService.ForGenerated<T>(_authenticated, _settings);
}
