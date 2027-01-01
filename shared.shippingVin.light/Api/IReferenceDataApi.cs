using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Settings;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit des données de référence publiques (app client et magasin).</summary>
public interface IReferenceDataApi
{
    /// <summary>Villes actives uniquement (écran 04, inscription magasin).</summary>
    [Get("/" + ApiRoutes.Cities.Base)]
    Task<IReadOnlyList<CityResponse>> GetCitiesAsync(CancellationToken cancellationToken = default);

    /// <summary>Catégories actives, dans l'ordre d'affichage (écran 06).</summary>
    [Get("/" + ApiRoutes.Categories.Base)]
    Task<IReadOnlyList<CategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    /// <summary>Moyens de paiement activés par l'admin, dans l'ordre d'affichage (écran 09).</summary>
    [Get("/" + ApiRoutes.Payments.Methods)]
    Task<IReadOnlyList<PaymentMethodResponse>> GetPaymentMethodsAsync(CancellationToken cancellationToken = default);

    /// <summary>Numéro du support réglé par l'admin (« Aide et réclamations » du Profil).</summary>
    [Get("/" + ApiRoutes.Support.Base)]
    Task<SupportContactResponse> GetSupportContactAsync(CancellationToken cancellationToken = default);
}
