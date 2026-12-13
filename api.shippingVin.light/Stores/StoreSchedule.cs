using shared.shippingVin.light.Contracts.Stores;

namespace api.shippingVin.light.Stores;

/// <summary>
/// Calcule « ouvert maintenant / ferme à / ouvre à » à partir des horaires hebdomadaires, dans le fuseau de la ville.
/// - Un créneau dont la fermeture est plus tôt que l'ouverture finit le lendemain (ex. samedi 18:00 → 02:00 dimanche) ;
///   le dimanche à 01:00 le magasin est donc ouvert grâce au créneau du samedi.
/// - Jour marqué fermé, jour absent ou ouverture = fermeture : pas de créneau ce jour-là.
/// - « Fermer temporairement » (isAcceptingOrders = false) : fermé, sans prochaine ouverture annoncée.
/// </summary>
public static class StoreSchedule
{
    public static StoreOpenStatus Compute(
        IEnumerable<OpeningHoursDto> openingHours,
        bool isAcceptingOrders,
        DateTimeOffset now,
        TimeZoneInfo timeZone)
    {
        if (!isAcceptingOrders)
        {
            return new StoreOpenStatus(false, null, null, false);
        }

        var byDay = openingHours
            .GroupBy(h => h.DayOfWeek)
            .ToDictionary(g => g.Key, g => g.First());

        var localNow = TimeZoneInfo.ConvertTime(now, timeZone).DateTime;
        var today = localNow.Date;

        // Créneau de la veille (peut déborder après minuit) puis celui du jour.
        foreach (var day in new[] { today.AddDays(-1), today })
        {
            if (SlotOf(byDay, day) is var (start, end) && start <= localNow && localNow < end)
            {
                return new StoreOpenStatus(true, ToOffset(end, timeZone), null, true);
            }
        }

        for (var i = 0; i <= 7; i++)
        {
            if (SlotOf(byDay, today.AddDays(i)) is var (start, _) && start > localNow)
            {
                return new StoreOpenStatus(false, null, ToOffset(start, timeZone), true);
            }
        }

        return new StoreOpenStatus(false, null, null, true);
    }

    /// <summary>Début et fin (heure locale) du créneau du jour <paramref name="date"/>, ou null si fermé ce jour-là.</summary>
    private static (DateTime Start, DateTime End)? SlotOf(IReadOnlyDictionary<DayOfWeek, OpeningHoursDto> byDay, DateTime date)
    {
        if (!byDay.TryGetValue(date.DayOfWeek, out var hours) || hours.IsClosed || hours.Opens == hours.Closes)
        {
            return null;
        }

        var start = date + hours.Opens.ToTimeSpan();
        var end = (hours.Closes > hours.Opens ? date : date.AddDays(1)) + hours.Closes.ToTimeSpan();
        return (start, end);
    }

    private static DateTimeOffset ToOffset(DateTime local, TimeZoneInfo timeZone) =>
        new(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), timeZone.GetUtcOffset(local));
}
