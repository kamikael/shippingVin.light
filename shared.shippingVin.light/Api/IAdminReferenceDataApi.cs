using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Settings;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit du back office pour les villes, catégories et paramètres (écran A6, rôle Admin).</summary>
[Headers("Authorization: Bearer")]
public interface IAdminReferenceDataApi
{
    // ---------- Villes ----------

    [Get("/" + ApiRoutes.Admin.Cities)]
    Task<IReadOnlyList<AdminCityResponse>> GetCitiesAsync(CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.Cities)]
    Task<AdminCityResponse> CreateCityAsync([Body] SaveCityRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.Admin.CityById)]
    Task<AdminCityResponse> UpdateCityAsync(Guid id, [Body] SaveCityRequest request, CancellationToken cancellationToken = default);

    /// <summary>409 si la ville est utilisée : la passer en Inactive à la place.</summary>
    [Delete("/" + ApiRoutes.Admin.CityById)]
    Task DeleteCityAsync(Guid id, CancellationToken cancellationToken = default);

    // ---------- Catégories ----------

    [Get("/" + ApiRoutes.Admin.Categories)]
    Task<IReadOnlyList<AdminCategoryResponse>> GetCategoriesAsync(CancellationToken cancellationToken = default);

    [Post("/" + ApiRoutes.Admin.Categories)]
    Task<AdminCategoryResponse> CreateCategoryAsync([Body] SaveCategoryRequest request, CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.Admin.CategoryById)]
    Task<AdminCategoryResponse> UpdateCategoryAsync(Guid id, [Body] SaveCategoryRequest request, CancellationToken cancellationToken = default);

    /// <summary>Nouvel ordre d'affichage (puces de l'écran A6) : toutes les catégories, chacune une fois.</summary>
    [Put("/" + ApiRoutes.Admin.CategoriesOrder)]
    Task<IReadOnlyList<AdminCategoryResponse>> ReorderCategoriesAsync([Body] ReorderCategoriesRequest request, CancellationToken cancellationToken = default);

    /// <summary>409 si la catégorie est utilisée : la désactiver à la place.</summary>
    [Delete("/" + ApiRoutes.Admin.CategoryById)]
    Task DeleteCategoryAsync(Guid id, CancellationToken cancellationToken = default);

    // ---------- Paramètres ----------

    [Get("/" + ApiRoutes.Admin.Settings)]
    Task<PlatformSettingsResponse> GetSettingsAsync(CancellationToken cancellationToken = default);

    [Put("/" + ApiRoutes.Admin.Settings)]
    Task<PlatformSettingsResponse> UpdateSettingsAsync([Body] UpdatePlatformSettingsRequest request, CancellationToken cancellationToken = default);
}
