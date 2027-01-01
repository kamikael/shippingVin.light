using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;

namespace mobile.shippingVin.light.Services.Api;

public static class ApiServiceCollectionExtensions
{
    /// <summary>
    /// Clients Refit du projet shared, tous authentifiés (le JWT n'est ajouté que si l'utilisateur est connecté).
    /// Noms des specs → interfaces : ICatalogueApi = IStoresApi, IMagasinsApi = IStoreSpaceApi.
    /// </summary>
    public static IServiceCollection AddBoitExpressApi(this IServiceCollection services)
    {
        services.AddSingleton(sp => new ApiHttpClients(
            sp.GetRequiredService<IConnectivityService>(),
            () => sp.GetRequiredService<AuthSession>()));

        services.AddSingleton<SessionStore>();
        services.AddSingleton<AuthSession>();

        services.AddApi<IAuthApi>();
        services.AddApi<IReferenceDataApi>();
        services.AddApi<IDevicesApi>(); // jetons des notifications push
        services.AddApi<IStoresApi>();
        services.AddApi<IStoreSpaceApi>();
        services.AddApi<IStoreProductsApi>();
        services.AddApi<IStoreOfferApi>();
        services.AddApi<IStoreOrdersApi>();
        services.AddApi<IOrdersApi>();
        services.AddApi<IPaymentsApi>();
        services.AddApi<IDriverSpaceApi>();
        services.AddApi<IFilesApi>();
        return services;
    }

    private static void AddApi<T>(this IServiceCollection services) where T : class =>
        services.AddSingleton(sp => sp.GetRequiredService<ApiHttpClients>().CreateAuthenticated<T>());
}
