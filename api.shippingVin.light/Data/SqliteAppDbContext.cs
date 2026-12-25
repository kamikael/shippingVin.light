using api.shippingVin.light.Orders;
using api.shippingVin.light.Settings;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Data;

/// <summary>
/// Variante SQLite d'<see cref="AppDbContext"/>, pour le développement local uniquement (Database:Provider = Sqlite).
/// Même modèle, avec ses propres migrations (Data/Migrations/Sqlite) et deux ajustements :
/// - decimal stockés en REAL : SQLite range les decimal en TEXT et comparerait '600' &lt; '5000' comme du texte
///   (contraintes et tris faux). Les montants sont en FCFA entiers : aucune perte en double ;
/// - contrainte « ligne unique » des paramètres : SQLite stocke les Guid en majuscules ;
/// - version des commandes (concurrence optimiste) : pas de xmin en SQLite, colonne incrémentée à chaque modification.
/// La production reste sur PostgreSQL.
/// </summary>
public sealed class SqliteAppDbContext(DbContextOptions<SqliteAppDbContext> options) : AppDbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);
        configurationBuilder.Properties<decimal>().HaveConversion<double>();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Model.FindEntityType(typeof(PlatformSettings))!.RemoveCheckConstraint(PlatformSettingsConfiguration.SingletonCheckName);
        modelBuilder.Entity<PlatformSettings>().ToTable(t => t.HasCheckConstraint(
            PlatformSettingsConfiguration.SingletonCheckName,
            $"upper(id) = '{Settings.PlatformSettings.SingletonId.ToString().ToUpperInvariant()}'"));

        modelBuilder.Entity<Order>().Property(o => o.Version).ValueGeneratedNever().IsConcurrencyToken();
        modelBuilder.Entity<Payments.Payment>().Property(p => p.RawResponse).HasColumnType("TEXT"); // jsonb : PostgreSQL seulement
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        BumpOrderVersions();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        BumpOrderVersions();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Équivalent de xmin : la mise à jour échoue si une autre requête a modifié la commande entre-temps.</summary>
    private void BumpOrderVersions()
    {
        foreach (var entry in ChangeTracker.Entries<Order>().Where(e => e.State == EntityState.Modified))
        {
            entry.Entity.Version++;
        }
    }
}
