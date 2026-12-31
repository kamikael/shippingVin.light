using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Orders;

/// <summary>Référence suivante « BX-1042 » (commandes de l'API et du jeu de démo), à appeler dans la transaction d'écriture.</summary>
public static class OrderReferences
{
    public static async Task<string> NextAsync(AppDbContext db, CancellationToken cancellationToken)
    {
        long number;
        if (db.Database.IsNpgsql())
        {
            number = await db.Database
                .SqlQueryRaw<long>($"SELECT nextval('{OrderConfiguration.ReferenceSequence}') AS \"Value\"")
                .SingleAsync(cancellationToken);
        }
        else
        {
            // SQLite (développement) : pas de séquence ; les écritures y sont sérialisées par la transaction.
            number = await db.Database
                .SqlQueryRaw<long>(
                    $"SELECT COALESCE(MAX(CAST(substr(reference, 4) AS INTEGER)), {OrderConfiguration.FirstReferenceNumber - 1}) + 1 AS \"Value\" FROM orders")
                .SingleAsync(cancellationToken);
        }

        return $"BX-{number}";
    }
}
