using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Settings;

/// <summary>
/// Accès aux paramètres de la plateforme, lus à chaque inscription, commande, paiement…
/// Gardés en mémoire ; le cache est vidé à chaque modification.
/// </summary>
public interface ISettingsService
{
    Task<PlatformSettingsResponse> GetAsync(CancellationToken cancellationToken = default);

    Task<PlatformSettingsResponse> UpdateAsync(UpdatePlatformSettingsRequest request, Guid adminId, CancellationToken cancellationToken = default);
}

public sealed class SettingsService(AppDbContext db, IMemoryCache cache) : ISettingsService
{
    private const string CacheKey = "platform-settings";

    // Filet de sécurité si l'API tourne un jour sur plusieurs serveurs (le vidage ne touche que le serveur local).
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    public async Task<PlatformSettingsResponse> GetAsync(CancellationToken cancellationToken = default) =>
        await cache.GetOrCreateAsync(CacheKey, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = MaxAge;
            var settings = await db.Set<PlatformSettings>().AsNoTracking()
                .Include(s => s.UpdatedBy)
                .SingleAsync(s => s.Id == PlatformSettings.SingletonId, cancellationToken);
            return ToResponse(settings);
        }) ?? throw new InvalidOperationException("Paramètres de la plateforme introuvables.");

    public async Task<PlatformSettingsResponse> UpdateAsync(
        UpdatePlatformSettingsRequest request,
        Guid adminId,
        CancellationToken cancellationToken = default)
    {
        var settings = await db.Set<PlatformSettings>()
            .Include(s => s.UpdatedBy)
            .SingleAsync(s => s.Id == PlatformSettings.SingletonId, cancellationToken);

        settings.CommissionPercent = request.CommissionPercent;
        settings.MinimumAge = request.MinimumAge;
        settings.StoreAcceptanceTimeoutMinutes = request.StoreAcceptanceTimeoutMinutes;
        settings.DriverSearchTimeoutMinutes = request.DriverSearchTimeoutMinutes;
        settings.MtnMobileMoneyEnabled = request.MtnMobileMoneyEnabled;
        settings.OrangeMoneyEnabled = request.OrangeMoneyEnabled;
        settings.CashOnDeliveryEnabled = request.CashOnDeliveryEnabled;
        settings.WeeklyOfferTitle = Clean(request.WeeklyOfferTitle);
        settings.WeeklyOfferDetails = settings.WeeklyOfferTitle is null ? null : Clean(request.WeeklyOfferDetails);
        settings.WeeklyOfferEndsOn = settings.WeeklyOfferTitle is null ? null : request.WeeklyOfferEndsOn;
        settings.UpdatedById = adminId;

        await db.SaveChangesAsync(cancellationToken);
        cache.Remove(CacheKey);

        await db.Entry(settings).Reference(s => s.UpdatedBy).LoadAsync(cancellationToken);
        return ToResponse(settings);
    }

    private static PlatformSettingsResponse ToResponse(PlatformSettings s) => new(
        s.CommissionPercent,
        s.MinimumAge,
        s.StoreAcceptanceTimeoutMinutes,
        s.DriverSearchTimeoutMinutes,
        s.MtnMobileMoneyEnabled,
        s.OrangeMoneyEnabled,
        s.CashOnDeliveryEnabled,
        s.UpdatedAt,
        s.UpdatedBy?.FullName,
        s.WeeklyOfferTitle,
        s.WeeklyOfferDetails,
        s.WeeklyOfferEndsOn);

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}

/// <summary>Moyens de paiement et leur libellé, dans l'ordre d'affichage de l'écran 09.</summary>
public static class PaymentMethods
{
    public static readonly IReadOnlyList<PaymentMethodResponse> All =
    [
        new(PaymentMethod.MtnMobileMoney, "MTN Mobile Money"),
        new(PaymentMethod.OrangeMoney, "Orange Money"),
        new(PaymentMethod.CashOnDelivery, "Paiement à la livraison"),
    ];
}

public static class PlatformSettingsExtensions
{
    /// <summary>Offre à afficher sur l'accueil le <paramref name="today"/> (date de Douala) : masquée après sa date de fin.</summary>
    public static WeeklyOfferResponse WeeklyOfferOn(this PlatformSettingsResponse settings, DateOnly today) =>
        settings.WeeklyOfferTitle is { Length: > 0 } title && (settings.WeeklyOfferEndsOn is null || today <= settings.WeeklyOfferEndsOn)
            ? new WeeklyOfferResponse(true, title, settings.WeeklyOfferDetails)
            : WeeklyOfferResponse.None;

    public static bool IsEnabled(this PlatformSettingsResponse settings, PaymentMethod method) => method switch
    {
        PaymentMethod.MtnMobileMoney => settings.MtnMobileMoneyEnabled,
        PaymentMethod.OrangeMoney => settings.OrangeMoneyEnabled,
        PaymentMethod.CashOnDelivery => settings.CashOnDeliveryEnabled,
        _ => false
    };
}
