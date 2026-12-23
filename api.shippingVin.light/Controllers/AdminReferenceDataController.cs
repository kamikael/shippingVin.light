using api.shippingVin.light.Auth;
using api.shippingVin.light.Catalog;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Settings;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Settings;

namespace api.shippingVin.light.Controllers;

/// <summary>
/// Back office, écran A6 : villes, catégories et paramètres de la plateforme.
/// Une ville ou une catégorie utilisée ne peut pas être supprimée (409) : on la désactive.
/// </summary>
[ApiController]
[Authorize(Roles = AppRoles.Admin)]
[Produces("application/json")]
[Tags("Admin · Villes et paramètres")]
public sealed class AdminReferenceDataController(AppDbContext db, ISettingsService settings) : ControllerBase
{
    private const string DefaultCountryCode = "CM";
    private const string DefaultTimeZoneId = "Africa/Douala";

    // ---------- Villes ----------

    [HttpGet(ApiRoutes.Admin.Cities)]
    public async Task<IReadOnlyList<AdminCityResponse>> GetCities(CancellationToken cancellationToken) =>
        await db.Cities.AsNoTracking()
            .OrderBy(c => c.Status).ThenBy(c => c.Name)
            .Select(c => new AdminCityResponse(
                c.Id, c.Name, c.CountryCode, c.TimeZoneId, c.DeliveryFee, c.Status, c.Latitude, c.Longitude, c.DeliveryRadiusKm,
                db.Stores.Count(s => s.Cities.Any(sc => sc.CityId == c.Id)),
                null)) // Livreurs : ajoutés avec l'Epic Livreurs.
            .ToListAsync(cancellationToken);

    [HttpPost(ApiRoutes.Admin.Cities)]
    [ProducesResponseType<AdminCityResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminCityResponse>> CreateCity(SaveCityRequest request, CancellationToken cancellationToken)
    {
        var city = new City();
        Apply(city, request);
        await EnsureCityNameAvailableAsync(city, cancellationToken);

        db.Cities.Add(city);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, await CityResponseAsync(city.Id, cancellationToken));
    }

    [HttpPut(ApiRoutes.Admin.CityById)]
    [ProducesResponseType<AdminCityResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminCityResponse> UpdateCity(Guid id, SaveCityRequest request, CancellationToken cancellationToken)
    {
        var city = await db.Cities.FindAsync([id], cancellationToken)
            ?? throw ApiException.NotFound("Ville introuvable.", "city_not_found");

        Apply(city, request);
        await EnsureCityNameAvailableAsync(city, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return await CityResponseAsync(city.Id, cancellationToken);
    }

    /// <summary>Supprime une ville jamais utilisée. Sinon 409 : la passer en Inactive.</summary>
    [HttpDelete(ApiRoutes.Admin.CityById)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCity(Guid id, CancellationToken cancellationToken)
    {
        var city = await db.Cities.FindAsync([id], cancellationToken)
            ?? throw ApiException.NotFound("Ville introuvable.", "city_not_found");

        if (await db.Stores.AnyAsync(s => s.Cities.Any(sc => sc.CityId == id), cancellationToken))
        {
            throw ApiException.Conflict(
                "Cette ville a des magasins : elle ne peut pas être supprimée. Passez-la en « Inactive ».", "in_use");
        }

        // Toute autre référence (livreurs, commandes… à venir) est bloquée par la base : 409 via le middleware d'erreurs.
        db.Cities.Remove(city);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---------- Catégories ----------

    [HttpGet(ApiRoutes.Admin.Categories)]
    public async Task<IReadOnlyList<AdminCategoryResponse>> GetCategories(CancellationToken cancellationToken) =>
        await db.Categories.AsNoTracking()
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name)
            .Select(c => new AdminCategoryResponse(c.Id, c.Name, c.Group, c.DisplayOrder, c.IsActive))
            .ToListAsync(cancellationToken);

    [HttpPost(ApiRoutes.Admin.Categories)]
    [ProducesResponseType<AdminCategoryResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AdminCategoryResponse>> CreateCategory(SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        var category = new Category();
        Apply(category, request);
        await EnsureCategoryNameAvailableAsync(category, cancellationToken);

        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created, ToResponse(category));
    }

    [HttpPut(ApiRoutes.Admin.CategoryById)]
    [ProducesResponseType<AdminCategoryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<AdminCategoryResponse> UpdateCategory(Guid id, SaveCategoryRequest request, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FindAsync([id], cancellationToken)
            ?? throw ApiException.NotFound("Catégorie introuvable.", "category_not_found");

        Apply(category, request);
        await EnsureCategoryNameAvailableAsync(category, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        return ToResponse(category);
    }

    /// <summary>Range les catégories dans l'ordre donné (ordre d'affichage 0, 10, 20… pour laisser de la place).</summary>
    [HttpPut(ApiRoutes.Admin.CategoriesOrder)]
    [ProducesResponseType<IReadOnlyList<AdminCategoryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IReadOnlyList<AdminCategoryResponse>> ReorderCategories(ReorderCategoriesRequest request, CancellationToken cancellationToken)
    {
        var categories = await db.Categories.ToListAsync(cancellationToken);
        if (request.CategoryIds.Count != categories.Count || !categories.Select(c => c.Id).ToHashSet().SetEquals(request.CategoryIds))
        {
            throw new FluentValidation.ValidationException([new FluentValidation.Results.ValidationFailure(
                nameof(ReorderCategoriesRequest.CategoryIds),
                "La liste doit contenir toutes les catégories, chacune une seule fois. Rechargez la page.")]);
        }

        for (var i = 0; i < request.CategoryIds.Count; i++)
        {
            categories.Single(c => c.Id == request.CategoryIds[i]).DisplayOrder = i * 10;
        }

        await db.SaveChangesAsync(cancellationToken);
        return await GetCategories(cancellationToken);
    }

    /// <summary>
    /// Supprime une catégorie jamais utilisée. Si des produits l'utilisent, la base refuse
    /// (clé étrangère en Restrict) et l'API répond 409 : la désactiver à la place.
    /// </summary>
    [HttpDelete(ApiRoutes.Admin.CategoryById)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteCategory(Guid id, CancellationToken cancellationToken)
    {
        var category = await db.Categories.FindAsync([id], cancellationToken)
            ?? throw ApiException.NotFound("Catégorie introuvable.", "category_not_found");

        db.Categories.Remove(category);
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    // ---------- Paramètres ----------

    [HttpGet(ApiRoutes.Admin.Settings)]
    public Task<PlatformSettingsResponse> GetSettings(CancellationToken cancellationToken) =>
        settings.GetAsync(cancellationToken);

    /// <summary>Modifie les paramètres. La nouvelle commission ne s'applique qu'aux commandes créées ensuite.</summary>
    [HttpPut(ApiRoutes.Admin.Settings)]
    [ProducesResponseType<PlatformSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public Task<PlatformSettingsResponse> UpdateSettings(UpdatePlatformSettingsRequest request, CancellationToken cancellationToken) =>
        settings.UpdateAsync(request, User.GetUserId(), cancellationToken);

    // ---------- Aides ----------

    private static void Apply(City city, SaveCityRequest request)
    {
        city.Name = request.Name.Trim();
        city.DeliveryFee = request.DeliveryFee;
        city.Status = request.Status;
        city.Latitude = request.Latitude;
        city.Longitude = request.Longitude;
        city.DeliveryRadiusKm = request.DeliveryRadiusKm;
        city.CountryCode = (request.CountryCode ?? DefaultCountryCode).Trim().ToUpperInvariant();
        city.TimeZoneId = request.TimeZoneId?.Trim() ?? DefaultTimeZoneId;
    }

    private static void Apply(Category category, SaveCategoryRequest request)
    {
        category.Name = request.Name.Trim();
        category.Group = request.Group;
        category.DisplayOrder = request.DisplayOrder;
        category.IsActive = request.IsActive;
    }

    private async Task EnsureCityNameAvailableAsync(City city, CancellationToken cancellationToken)
    {
        var taken = await db.Cities.AnyAsync(
            c => c.Id != city.Id && c.CountryCode == city.CountryCode && c.Name.ToLower() == city.Name.ToLower(),
            cancellationToken);
        if (taken)
        {
            throw ApiException.Conflict($"La ville « {city.Name} » existe déjà.", "duplicate");
        }
    }

    private async Task EnsureCategoryNameAvailableAsync(Category category, CancellationToken cancellationToken)
    {
        var taken = await db.Categories.AnyAsync(
            c => c.Id != category.Id && c.Name.ToLower() == category.Name.ToLower(), cancellationToken);
        if (taken)
        {
            throw ApiException.Conflict($"La catégorie « {category.Name} » existe déjà.", "duplicate");
        }
    }

    private Task<AdminCityResponse> CityResponseAsync(Guid id, CancellationToken cancellationToken) =>
        db.Cities.AsNoTracking()
            .Where(c => c.Id == id)
            .Select(c => new AdminCityResponse(
                c.Id, c.Name, c.CountryCode, c.TimeZoneId, c.DeliveryFee, c.Status, c.Latitude, c.Longitude, c.DeliveryRadiusKm,
                db.Stores.Count(s => s.Cities.Any(sc => sc.CityId == c.Id)),
                null))
            .SingleAsync(cancellationToken);

    private static AdminCategoryResponse ToResponse(Category c) => new(c.Id, c.Name, c.Group, c.DisplayOrder, c.IsActive);
}
