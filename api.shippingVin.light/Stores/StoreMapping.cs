using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Stores;

public static class StoreQueries
{
    /// <summary>
    /// Seuls les magasins validés, non suspendus, d'une ville active sont visibles des clients.
    /// Toute requête du catalogue public doit passer par ce filtre.
    /// </summary>
    public static IQueryable<Store> VisibleToPublic(this IQueryable<Store> stores) =>
        stores.Where(s => s.Status == StoreStatus.Active && s.City.Status == CityStatus.Active);

    public static IQueryable<Store> WithDetails(this IQueryable<Store> stores) => stores
        .Include(s => s.City)
        .Include(s => s.OpeningHours)
        .Include(s => s.Documents)
        .AsSplitQuery();
}

public static class StoreMapping
{
    /// <summary>Horaires par défaut à l'inscription : tous les jours 09:00 – 21:00, modifiables ensuite.</summary>
    public static List<StoreOpeningHours> DefaultOpeningHours() =>
        Enum.GetValues<DayOfWeek>()
            .Select(day => new StoreOpeningHours { DayOfWeek = day, Opens = new TimeOnly(9, 0), Closes = new TimeOnly(21, 0) })
            .ToList();

    public static OpeningHoursDto ToDto(this StoreOpeningHours h) => new(h.DayOfWeek, h.Opens, h.Closes, h.IsClosed);

    /// <summary>Nécessite City et OpeningHours chargés.</summary>
    public static StoreOpenStatus OpenStatus(this Store store, DateTimeOffset now) => StoreSchedule.Compute(
        store.OpeningHours.Select(ToDto),
        store.IsAcceptingOrders,
        now,
        TimeZoneInfo.FindSystemTimeZoneById(store.City.TimeZoneId));

    /// <summary>Nécessite <see cref="StoreQueries.WithDetails"/>.</summary>
    public static StoreProfileResponse ToProfile(this Store store, DateTimeOffset now) => new(
        store.Id,
        store.Name,
        store.PhoneNumber,
        store.Address,
        store.CityId,
        store.City.Name,
        store.Latitude,
        store.Longitude,
        store.LogoUrl,
        store.FacadePhotoUrl,
        store.Status,
        store.RejectionReason,
        store.IsAcceptingOrders,
        store.CreatedAt,
        store.ValidatedAt,
        store.OpeningHours.OrderBy(h => h.DayOfWeek).Select(ToDto).ToList(),
        store.Documents.OrderBy(d => d.Type)
            .Select(d => new StoreDocumentResponse(d.Id, d.Type, d.FileUrl, d.UpdatedAt))
            .ToList(),
        store.OpenStatus(now));

    public static StoreSummaryResponse ToSummary(this Store store, DateTimeOffset now) => new(
        store.Id,
        store.Name,
        store.Address,
        store.CityId,
        store.Latitude,
        store.Longitude,
        store.LogoUrl,
        store.FacadePhotoUrl,
        store.OpenStatus(now));
}
