using admin.shippingVin.light.Auth;
using shared.shippingVin.light.Api;

namespace admin.shippingVin.light.Api;

public static class ApiServiceCollectionExtensions
{
    /// <summary>Clients Refit de l'API (projet shared), un jeu par circuit, tous authentifiés avec le jeton de l'admin.</summary>
    public static IServiceCollection AddBoitExpressApi(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<ApiOptions>()
            .Bind(configuration.GetSection(ApiOptions.SectionName))
            .Validate(o => Uri.TryCreate(o.BaseUrl, UriKind.Absolute, out _), "Api:BaseUrl manquant ou invalide (adresse de l'API).")
            .ValidateOnStart();

        services.AddSingleton<ApiHttp>();

        services.AddAuthenticatedApi<IAuthApi>();
        services.AddAuthenticatedApi<IAdminApi>();
        services.AddAuthenticatedApi<IAdminStoresApi>();
        services.AddAuthenticatedApi<IAdminOffersApi>();
        services.AddAuthenticatedApi<IAdminOrdersApi>();
        services.AddAuthenticatedApi<IAdminDriversApi>();
        services.AddAuthenticatedApi<IAdminCustomersApi>();
        services.AddAuthenticatedApi<IAdminReferenceDataApi>();
        services.AddAuthenticatedApi<IReferenceDataApi>();
        services.AddAuthenticatedApi<IFilesApi>();
        return services;
    }

    private static void AddAuthenticatedApi<T>(this IServiceCollection services) where T : class =>
        services.AddScoped(sp => sp.GetRequiredService<ApiHttp>()
            .CreateAuthenticated<T>(new AuthTokenHandler(sp.GetRequiredService<AdminAuthService>())));
}
