using api.shippingVin.light.Stores;
using shared.shippingVin.light.Contracts.Stores;

namespace api.shippingVin.light.Tests.Shared;

/// <summary>Badge « Ouvert · ferme à 22 h » : calculé aux horaires du magasin, à l'heure de Douala (UTC+1).</summary>
public sealed class StoreOpenStatusTextTests
{
    private static readonly TimeSpan Douala = TimeSpan.FromHours(1);

    /// <summary>Mercredi 16/12/2026 à 12:00 à Douala.</summary>
    private static readonly DateTimeOffset WednesdayNoon = new(2026, 12, 16, 12, 0, 0, Douala);

    [Fact]
    public void Open_store_shows_closing_hour()
    {
        var status = new StoreOpenStatus(true, new DateTimeOffset(2026, 12, 16, 22, 0, 0, Douala), null, true);

        Assert.Equal("Ouvert · ferme à 22 h", StoreOpenStatusText.Format(status, WednesdayNoon));
    }

    [Fact]
    public void Closed_store_shows_next_opening_today_tomorrow_or_day_name()
    {
        var at = (int day, int h, int m) => new StoreOpenStatus(false, null, new DateTimeOffset(2026, 12, day, h, m, 0, Douala), true);

        Assert.Equal("Fermé · ouvre à 18 h 30", StoreOpenStatusText.Format(at(16, 18, 30), WednesdayNoon));
        Assert.Equal("Fermé · ouvre demain à 9 h", StoreOpenStatusText.Format(at(17, 9, 0), WednesdayNoon));
        Assert.Equal("Fermé · ouvre lundi à 9 h", StoreOpenStatusText.Format(at(21, 9, 0), WednesdayNoon));
    }

    [Fact]
    public void Paused_store_shows_closed_only() =>
        Assert.Equal("Fermé", StoreOpenStatusText.Format(new StoreOpenStatus(false, null, null, false), WednesdayNoon));

    /// <summary>
    /// Critère d'acceptation : l'état suit les horaires à l'heure de Douala, quel que soit le fuseau du serveur ou du téléphone.
    /// 23 h 30 à Douala = 22 h 30 UTC : le magasin (9 h – 22 h) est fermé et rouvre le lendemain à 9 h.
    /// </summary>
    [Fact]
    public void Status_follows_douala_time()
    {
        var hours = StoreMapping.DefaultOpeningHours().Select(h => h.ToDto()).ToList();
        var utcNow = new DateTimeOffset(2026, 12, 16, 22, 30, 0, TimeSpan.Zero);

        var status = StoreMapping.OpenStatus(hours, true, "Africa/Douala", utcNow);
        var text = StoreOpenStatusText.Format(status, utcNow);

        Assert.False(status.IsOpenNow);
        Assert.Equal(Douala, status.NextOpeningAt!.Value.Offset);
        Assert.StartsWith("Fermé · ouvre demain à ", text);
    }
}
