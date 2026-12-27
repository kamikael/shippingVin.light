using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Payments;

/// <summary>Espèces à reverser par un livreur (tuile « Espèces à reverser », colonne A3).</summary>
public sealed record DriverCash(Guid DriverId, string DriverName, decimal ToRemit, int Orders);

/// <summary>
/// Paiements à la livraison : enregistrés à la remise (<see cref="Payment"/> en espèces, réussi) ; leur total par livreur
/// = espèces encaissées qu'il doit reverser à la plateforme.
/// </summary>
public static class CashPayments
{
    /// <summary>« Fournisseur » d'un paiement en espèces : pas d'agrégateur.</summary>
    public const string Provider = "Livraison";

    /// <summary>Espèces à reverser par un livreur.</summary>
    public static async Task<DriverCash> ForDriverAsync(AppDbContext db, Guid driverId, CancellationToken cancellationToken) =>
        (await ByDriverAsync(db, driverId, cancellationToken)).SingleOrDefault()
        ?? new DriverCash(driverId, await db.Users.Where(u => u.Id == driverId).Select(u => u.FullName).SingleOrDefaultAsync(cancellationToken) ?? "", 0, 0);

    /// <summary>Espèces à reverser de chaque livreur qui en a (back-office A3).</summary>
    public static Task<IReadOnlyList<DriverCash>> AllDriversAsync(AppDbContext db, CancellationToken cancellationToken) =>
        ByDriverAsync(db, null, cancellationToken);

    private static async Task<IReadOnlyList<DriverCash>> ByDriverAsync(AppDbContext db, Guid? driverId, CancellationToken cancellationToken)
    {
        var rows = await db.Payments.AsNoTracking()
            .Where(p => p.Method == PaymentMethod.CashOnDelivery && p.Status == PaymentStatus.Paid && p.Order.DriverId != null)
            .Where(p => driverId == null || p.Order.DriverId == driverId)
            .Select(p => new { DriverId = p.Order.DriverId!.Value, Name = p.Order.Driver!.FullName, p.Amount })
            .ToListAsync(cancellationToken); // somme en mémoire : SQLite ne sait pas additionner des decimal

        return rows.GroupBy(r => r.DriverId)
            .Select(g => new DriverCash(g.Key, g.First().Name, g.Sum(r => r.Amount), g.Count()))
            .OrderByDescending(d => d.ToRemit)
            .ToList();
    }
}
