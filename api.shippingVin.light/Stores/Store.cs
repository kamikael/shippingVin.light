using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Stores;

/// <summary>
/// Magasin partenaire, situé dans une seule ville (celle où il vend et où ses commandes sont livrées).
/// Un compte (rôle Store) possède au plus un magasin.
/// </summary>
public class Store : BaseEntity
{
    public Guid OwnerId { get; set; }
    public AppUser Owner { get; set; } = null!;

    public string Name { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;

    /// <summary>Ville du magasin : ses clients y sont livrés, ses livreurs y travaillent.</summary>
    public Guid CityId { get; set; }
    public City City { get; set; } = null!;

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

    /// <summary>Durée de préparation (min) : 15 au départ, puis moyenne automatique de ses dernières commandes (payée → prête).</summary>
    public int AveragePreparationMinutes { get; set; } = Orders.DeliveryEstimate.DefaultPreparationMinutes;

    public List<StoreOpeningHours> OpeningHours { get; set; } = [];
    public List<StoreDocument> Documents { get; set; } = [];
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
        builder.Property(s => s.AveragePreparationMinutes).HasDefaultValue(Orders.DeliveryEstimate.DefaultPreparationMinutes);

        builder.HasOne(s => s.Owner).WithOne().HasForeignKey<Store>(s => s.OwnerId);
        builder.HasIndex(s => s.OwnerId).IsUnique();

        builder.HasOne(s => s.City).WithMany().HasForeignKey(s => s.CityId);
        builder.HasIndex(s => new { s.CityId, s.Status });

        builder.HasMany(s => s.OpeningHours).WithOne().HasForeignKey(h => h.StoreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(s => s.Documents).WithOne().HasForeignKey(d => d.StoreId).OnDelete(DeleteBehavior.Cascade);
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
