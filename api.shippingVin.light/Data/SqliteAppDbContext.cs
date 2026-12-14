using api.shippingVin.light.Settings;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Data;

/// <summary>
/// Variante SQLite d'<see cref="AppDbContext"/>, pour le développement local uniquement (Database:Provider = Sqlite).
/// Même modèle, avec ses propres migrations (Data/Migrations/Sqlite) et deux ajustements :
/// - decimal stockés en REAL : SQLite range les decimal en TEXT et comparerait '600' &lt; '5000' comme du texte
///   (contraintes et tris faux). Les montants sont en FCFA entiers : aucune perte en double ;
/// - contrainte « ligne unique » des paramètres : SQLite stocke les Guid en majuscules.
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
    }
}
