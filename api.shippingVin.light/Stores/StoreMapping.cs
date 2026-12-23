using api.shippingVin.light.Products;
using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using shared.shippingVin.light.Contracts.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Stores;

public static class StoreQueries
{
    /// <summary>
    /// Seuls les magasins validés, non suspendus, qui vendent dans au moins une ville active sont visibles des clients.
    /// Toute requête du catalogue public doit passer par ce filtre (et par <see cref="SellingIn"/> pour une ville).
    /// </summary>
    public static IQueryable<Store> VisibleToPublic(this IQueryable<Store> stores) =>
        stores.Where(s => s.Status == StoreStatus.Active && s.Cities.Any(c => c.City.Status == CityStatus.Active));

    /// <summary>Magasins qui vendent dans cette ville (table store_cities).</summary>
    public static IQueryable<Store> SellingIn(this IQueryable<Store> stores, Guid cityId) =>
        stores.Where(s => s.Cities.Any(c => c.CityId == cityId));

    /// <summary>
    /// Projection SQL directe (sans charger les entités) de ce qu'il faut pour une carte magasin du catalogue.
    /// <paramref name="products"/> : db.Products, pour compter les produits actifs dans la même requête.
    /// </summary>
    public static IQueryable<StoreCardRow> SelectCards(this IQueryable<Store> stores, IQueryable<Product> products) =>
        stores.Select(s => new StoreCardRow(
            s.Id,
            s.Name,
            s.Address,
            s.Cities.Select(c => c.CityId).ToList(),
            s.Latitude,
            s.Longitude,
            s.LogoUrl,
            s.FacadePhotoUrl,
            s.IsAcceptingOrders,
            s.Cities.OrderBy(c => c.City.Name).Select(c => c.City.TimeZoneId).FirstOrDefault() ?? StoreMapping.DefaultTimeZoneId,
            s.OpeningHours.Select(h => new OpeningHoursDto(h.DayOfWeek, h.Opens, h.Closes, h.IsClosed)).ToList(),
            products.Count(p => p.StoreId == s.Id && p.IsActive)));

    /// <summary>
    /// Recherche dans le nom du magasin (catalogue et back office) : mêmes règles que <see cref="ProductQueries.SearchByName"/>,
    /// chaque mot doit figurer, tirets et apostrophes = espaces.
    /// </summary>
    public static IQueryable<Store> SearchByName(this IQueryable<Store> stores, string? term, DatabaseFacade database)
    {
        foreach (var pattern in ProductQueries.WordPatterns(term))
        {
            stores = database.IsNpgsql()
                ? stores.Where(s => EF.Functions.ILike(SearchFunctions.Unaccent(s.Name), pattern, @"\"))
                : stores.Where(s => EF.Functions.Like(SearchFunctions.Unaccent(s.Name), pattern, @"\"));
        }

        return stores;
    }

    public static IQueryable<Store> WithDetails(this IQueryable<Store> stores) => stores
        .Include(s => s.Cities).ThenInclude(c => c.City)
        .Include(s => s.OpeningHours)
        .Include(s => s.Documents)
        .AsSplitQuery();
}

public static class StoreMapping
{
    /// <summary>Fuseau utilisé si le magasin n'a pas (encore) de ville : toutes les villes actuelles sont au Cameroun.</summary>
    public const string DefaultTimeZoneId = "Africa/Douala";

    /// <summary>Fuseau des horaires du magasin : celui de sa première ville (par nom). Nécessite Cities.City chargé.</summary>
    public static string TimeZoneId(this Store store) =>
        store.Cities.Select(c => c.City).OrderBy(c => c.Name).Select(c => c.TimeZoneId).FirstOrDefault() ?? DefaultTimeZoneId;

    /// <summary>« Douala, Yaoundé ». Nécessite Cities.City chargé.</summary>
    public static string CityNames(this Store store) =>
        string.Join(", ", store.Cities.Select(c => c.City.Name).Order());

    /// <summary>Horaires par défaut à l'inscription : tous les jours 09:00 – 21:00, modifiables ensuite.</summary>
    public static List<StoreOpeningHours> DefaultOpeningHours() =>
        Enum.GetValues<DayOfWeek>()
            .Select(day => new StoreOpeningHours { DayOfWeek = day, Opens = new TimeOnly(9, 0), Closes = new TimeOnly(21, 0) })
            .ToList();

    public static OpeningHoursDto ToDto(this StoreOpeningHours h) => new(h.DayOfWeek, h.Opens, h.Closes, h.IsClosed);

    /// <summary>Nécessite Cities.City et OpeningHours chargés.</summary>
    public static StoreOpenStatus OpenStatus(this Store store, DateTimeOffset now) =>
        OpenStatus(store.OpeningHours.Select(ToDto), store.IsAcceptingOrders, store.TimeZoneId(), now);

    public static StoreOpenStatus OpenStatus(
        IEnumerable<OpeningHoursDto> openingHours, bool isAcceptingOrders, string timeZoneId, DateTimeOffset now) =>
        StoreSchedule.Compute(openingHours, isAcceptingOrders, now, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId));

    /// <summary>Nécessite <see cref="StoreQueries.WithDetails"/>.</summary>
    public static StoreProfileResponse ToProfile(this Store store, DateTimeOffset now) => new(
        store.Id,
        store.Name,
        store.PhoneNumber,
        store.Address,
        store.Cities.Select(c => c.City).OrderBy(c => c.Name).Select(c => new StoreCityResponse(c.Id, c.Name)).ToList(),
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

    /// <summary>Carte magasin du catalogue, à partir de la projection SQL (l'état d'ouverture se calcule en C#).</summary>
    public static StoreSummaryResponse ToSummary(this StoreCardRow row, DateTimeOffset now) => new(
        row.Id,
        row.Name,
        row.Address,
        row.CityIds,
        row.Latitude,
        row.Longitude,
        row.LogoUrl,
        row.FacadePhotoUrl,
        OpenStatus(row.OpeningHours, row.IsAcceptingOrders, row.TimeZoneId, now),
        row.ProductsCount);
}

/// <summary>Ligne lue en base pour une carte magasin du catalogue.</summary>
public sealed record StoreCardRow(
    Guid Id,
    string Name,
    string Address,
    List<Guid> CityIds,
    double Latitude,
    double Longitude,
    string? LogoUrl,
    string? FacadePhotoUrl,
    bool IsAcceptingOrders,
    string TimeZoneId,
    List<OpeningHoursDto> OpeningHours,
    int ProductsCount);
