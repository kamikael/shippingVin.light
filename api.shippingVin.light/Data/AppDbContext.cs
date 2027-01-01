using api.shippingVin.light.Auth;
using api.shippingVin.light.Catalog;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Products;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Data.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace api.shippingVin.light.Data;

/// <summary>
/// Contexte EF Core de l'API, avec le schéma ASP.NET Identity (users, roles…).
/// Les tables métier ne sont pas déclarées ici d'avance : chaque Epic ajoute ses DbSet
/// et ses IEntityTypeConfiguration dans sa tâche « Modèle de données ».
///
/// Conventions :
/// - noms de tables et colonnes en snake_case (UseSnakeCaseNamingConvention, voir Program.cs) ;
/// - configurations d'entités découvertes automatiquement (IEntityTypeConfiguration de l'assembly) ;
/// - Id des BaseEntity générés côté application (Guid v7), jamais par la base ;
/// - CreatedAt / UpdatedAt en UTC, remplis automatiquement ;
/// - montants decimal en numeric(18,2) ;
/// - enums stockés en int (valeurs explicites dans shared) ;
/// - pas de suppression en cascade sur les entités métier (Restrict) : commandes et paiements ne disparaissent jamais par effet de bord.
///   Exception : une cascade configurée explicitement (OnDelete(DeleteBehavior.Cascade)) est conservée.
///
/// Base : PostgreSQL (migrations de Data/Migrations). En développement, SQLite possible via
/// <see cref="SqliteAppDbContext"/> (ses propres migrations, Data/Migrations/Sqlite).
/// </summary>
public class AppDbContext : IdentityDbContext<AppUser, AppRole, Guid>
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    /// <summary>Pour les contextes dérivés (SqliteAppDbContext).</summary>
    protected AppDbContext(DbContextOptions options) : base(options)
    {
    }

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<City> Cities => Set<City>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<PlatformSettings> PlatformSettings => Set<PlatformSettings>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<StoreOpeningHours> StoreOpeningHours => Set<StoreOpeningHours>();
    public DbSet<StoreDocument> StoreDocuments => Set<StoreDocument>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductPhoto> ProductPhotos => Set<ProductPhoto>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderLine> OrderLines => Set<OrderLine>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<Payments.Payment> Payments => Set<Payments.Payment>();
    public DbSet<Drivers.Driver> Drivers => Set<Drivers.Driver>();
    public DbSet<Drivers.DriverDocument> DriverDocuments => Set<Drivers.DriverDocument>();
    public DbSet<Drivers.CashRemittance> CashRemittances => Set<Drivers.CashRemittance>();
    public DbSet<Customers.CustomerReport> CustomerReports => Set<Customers.CustomerReport>();
    public DbSet<Devices.Device> Devices => Set<Devices.Device>();
    public DbSet<api.shippingVin.light.Offers.StoreOffer> StoreOffers => Set<api.shippingVin.light.Offers.StoreOffer>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder); // schéma Identity
        if (Database.IsNpgsql())
        {
            modelBuilder.HasPostgresExtension("pg_trgm"); // recherche par nom (index trigramme)
            modelBuilder.HasPostgresExtension("unaccent"); // recherche insensible aux accents
            modelBuilder.HasSequence<long>(OrderConfiguration.ReferenceSequence) // références BX-1001, BX-1002…
                .StartsAt(OrderConfiguration.FirstReferenceNumber);
        }

        modelBuilder.HasDbFunction(typeof(SearchFunctions).GetMethod(nameof(SearchFunctions.Unaccent))!)
            .HasName(SearchFunctions.UnaccentFunctionName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (!typeof(BaseEntity).IsAssignableFrom(entityType.ClrType))
            {
                // Tables Identity : on garde leurs cascades (claims, logins, tokens d'un utilisateur).
                continue;
            }

            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.HasKey(nameof(BaseEntity.Id));
            entity.Property(nameof(BaseEntity.Id)).ValueGeneratedNever();
            entity.Property(nameof(BaseEntity.CreatedAt)).IsRequired();
            entity.Property(nameof(BaseEntity.UpdatedAt)).IsRequired();

            foreach (var foreignKey in entityType.GetForeignKeys())
            {
                // Restrict par défaut, sauf cascade demandée explicitement dans une configuration
                // (ex. horaires et documents d'un magasin, qui n'existent pas sans lui).
                var explicitlyConfigured = ((IConventionForeignKey)foreignKey).GetDeleteBehaviorConfigurationSource()
                    == ConfigurationSource.Explicit;

                if (!foreignKey.IsOwnership && !explicitlyConfigured)
                {
                    foreignKey.DeleteBehavior = DeleteBehavior.Restrict;
                }
            }
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampAuditDates();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampAuditDates();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void StampAuditDates()
    {
        var now = DateTime.UtcNow;

        foreach (var entry in ChangeTracker.Entries<IAuditable>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.UpdatedAt = now;
                    break;
                case EntityState.Modified:
                    entry.Property(e => e.CreatedAt).IsModified = false;
                    entry.Entity.UpdatedAt = now;
                    break;
            }
        }
    }
}
