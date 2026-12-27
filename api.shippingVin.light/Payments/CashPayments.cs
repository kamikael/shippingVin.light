using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Payments;

/// <summary>Espèces à reverser par un livreur (tuile « Espèces à reverser », colonne A3).</summary>
public sealed record DriverCash(Guid DriverId, string DriverName, decimal ToRemit, int Deliveries);

/// <summary>
/// Paiements à la livraison : enregistrés à la remise (<see cref="Payment"/> en espèces, réussi) et ajoutés aux espèces
/// à reverser du livreur (Driver.CashToRemit), diminuées à chaque remise d'espèces à un admin.
/// </summary>
public static class CashPayments
{
    /// <summary>« Fournisseur » d'un paiement en espèces : pas d'agrégateur.</summary>
    public const string Provider = "Livraison";

    public static async Task<DriverCash> ForDriverAsync(AppDbContext db, Guid driverId, CancellationToken cancellationToken) =>
        await db.Drivers.AsNoTracking().Where(d => d.Id == driverId)
            .Select(d => new DriverCash(d.Id, d.User.FullName, d.CashToRemit, d.DeliveriesCount))
            .SingleAsync(cancellationToken);

    /// <summary>Livreurs qui ont des espèces à reverser (back-office A3), le plus gros montant d'abord.</summary>
    public static async Task<IReadOnlyList<DriverCash>> AllDriversAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        var drivers = await db.Drivers.AsNoTracking().Where(d => d.CashToRemit > 0)
            .Select(d => new DriverCash(d.Id, d.User.FullName, d.CashToRemit, d.DeliveriesCount))
            .ToListAsync(cancellationToken);
        return drivers.OrderByDescending(d => d.ToRemit).ToList(); // tri en mémoire : SQLite ne trie pas les decimal
    }
}
