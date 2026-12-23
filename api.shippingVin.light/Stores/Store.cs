using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Stores;

/// <summary>
/// Magasin partenaire. Un compte (rôle Store) possède au plus un magasin. Il vend dans une ou plusieurs villes
/// (<see cref="Cities"/>) ; son adresse et sa position sont celles de la boutique physique.
/// </summary>
public class Store : BaseEntity
{
    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;

    /// <summary>Villes où le magasin vend (au moins une).</summary>
    public List<StoreCity> Cities { get; set; } = [];

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    public string? LogoUrl { get; set; }
    public string? FacadePhotoUrl { get; set; }

    public StoreStatus Status { get; set; } = StoreStatus.Pending;

    /// <summary>Motif du dernier refus, visible par le magasin.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>false : « Fermer temporairement » (pause des commandes), indépendamment des horaires.</summary>
    public bool IsAcceptingOrders { get; set; } = true;

    public DateTime? ValidatedAt { get; set; }

    public List<StoreOpeningHours> OpeningHours { get; set; } = [];
    public List<StoreDocument> Documents { get; set; } = [];
}

/// <summary>Table d'association Store — City : une ville où le magasin vend.</summary>
public class StoreCity
{
    public Guid StoreId { get; set; }

    public Guid CityId { get; set; }
    public City City { get; set; } = null!;
}

/// <summary>Horaires d'un jour de la semaine.</summary>
public class StoreOpeningHours : BaseEntity
{
    public Guid StoreId { get; set; }

    public DayOfWeek DayOfWeek { get; set; }

    public TimeOnly Opens { get; set; }

    /// <summary>Plus tôt que <see cref="Opens"/> : fermeture après minuit, le lendemain.</summary>
    public TimeOnly Closes { get; set; }

    public bool IsClosed { get; set; }
}

/// <summary>Pièce justificative (fichier privé, lisible par l'admin). Une seule par type : un nouvel envoi remplace l'ancien.</summary>
public class StoreDocument : BaseEntity
{
    public Guid StoreId { get; set; }

    public StoreDocumentType Type { get; set; }

    public string FileUrl { get; set; } = string.Empty;
}

public class StoreConfiguration : IEntityTypeConfiguration<Store>
{
    public void Configure(EntityTypeBuilder<Store> builder)
    {
        builder.ToTable("stores");

        builder.Property(s => s.Name).HasMaxLength(120).IsRequired();
        builder.Property(s => s.PhoneNumber).HasMaxLength(20).IsRequired();
        builder.Property(s => s.Address).HasMaxLength(250).IsRequired();
        builder.Property(s => s.LogoUrl).HasMaxLength(500);
        builder.Property(s => s.FacadePhotoUrl).HasMaxLength(500);
        builder.Property(s => s.RejectionReason).HasMaxLength(300);
        builder.Property(s => s.IsAcceptingOrders).HasDefaultValue(true);

        builder.HasOne(s => s.Owner).WithOne().HasForeignKey<Store>(s => s.OwnerId);
        builder.HasIndex(s => s.OwnerId).IsUnique();

        builder.HasIndex(s => s.Status);
        builder.HasMany(s => s.Cities).WithOne().HasForeignKey(c => c.StoreId).OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(s => s.OpeningHours).WithOne().HasForeignKey(h => h.StoreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Documents).WithOne().HasForeignKey(d => d.StoreId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class StoreCityConfiguration : IEntityTypeConfiguration<StoreCity>
{
    public void Configure(EntityTypeBuilder<StoreCity> builder)
    {
        builder.ToTable("store_cities");
        builder.HasKey(c => new { c.StoreId, c.CityId });
        builder.HasOne(c => c.City).WithMany().HasForeignKey(c => c.CityId).OnDelete(DeleteBehavior.Restrict); // ville desservie non supprimable
        builder.HasIndex(c => c.CityId);
    }
}

public class StoreOpeningHoursConfiguration : IEntityTypeConfiguration<StoreOpeningHours>
{
    public void Configure(EntityTypeBuilder<StoreOpeningHours> builder)
    {
        builder.ToTable("store_opening_hours", t =>
            t.HasCheckConstraint("ck_store_opening_hours_day_of_week", "day_of_week BETWEEN 0 AND 6"));
        builder.HasIndex(h => new { h.StoreId, h.DayOfWeek }).IsUnique();
    }
}

public class StoreDocumentConfiguration : IEntityTypeConfiguration<StoreDocument>
{
    public void Configure(EntityTypeBuilder<StoreDocument> builder)
    {
        builder.ToTable("store_documents");
        builder.Property(d => d.FileUrl).HasMaxLength(500).IsRequired();
        builder.HasIndex(d => new { d.StoreId, d.Type }).IsUnique();
    }
}
