using api.shippingVin.light.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using api.shippingVin.light.Settings;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Catalog;
using shared.shippingVin.light.Contracts.Cities;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>Données de référence publiques : villes actives, catégories actives, moyens de paiement activés.</summary>
[ApiController]
[AllowAnonymous]
[Produces("application/json")]
[Tags("Référentiels")]
public sealed class ReferenceDataController(AppDbContext db, ISettingsService settings) : ControllerBase
{
    /// <summary>Villes actives uniquement (écran 04). Les villes « bientôt » ou inactives ne sont jamais renvoyées.</summary>
    [HttpGet(ApiRoutes.Cities.Base)]
    public async Task<IReadOnlyList<CityResponse>> GetCities(CancellationToken cancellationToken) =>
        await db.Cities.AsNoTracking()
            .Where(c => c.Status == CityStatus.Active)
            .OrderBy(c => c.Name)
            .Select(c => new CityResponse(c.Id, c.Name, c.CountryCode, c.DeliveryFee, c.Latitude, c.Longitude, c.DeliveryRadiusKm))
            .ToListAsync(cancellationToken);

    /// <summary>Catégories actives, dans l'ordre d'affichage (filtres de l'écran 06).</summary>
    [HttpGet(ApiRoutes.Categories.Base)]
    public async Task<IReadOnlyList<CategoryResponse>> GetCategories(CancellationToken cancellationToken) =>
        await db.Categories.AsNoTracking()
            .Where(c => c.IsActive)
            .OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryResponse(c.Id, c.Name, c.Group, c.DisplayOrder))
            .ToListAsync(cancellationToken);

    /// <summary>
    /// Moyens de paiement activés dans le back office (écran 09). Un moyen désactivé disparaît dès la modification :
    /// le cache des paramètres est vidé à chaque enregistrement.
    /// </summary>
    [HttpGet(ApiRoutes.Payments.Methods)]
    public async Task<IReadOnlyList<PaymentMethodResponse>> GetPaymentMethods(CancellationToken cancellationToken)
    {
        var current = await settings.GetAsync(cancellationToken);
        return PaymentMethods.All
            .Where(m => current.IsEnabled(m.Method))
            .ToList();
    }

    /// <summary>Numéro du support réglé par l'admin (« Aide et réclamations » du Profil) ; null s'il n'est pas saisi.</summary>
    [HttpGet(ApiRoutes.Support.Base)]
    public async Task<SupportContactResponse> GetSupportContact(CancellationToken cancellationToken) =>
        new((await settings.GetAsync(cancellationToken)).SupportPhone);
}
