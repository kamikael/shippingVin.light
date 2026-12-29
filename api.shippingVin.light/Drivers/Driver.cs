using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Drivers;

/// <summary>
/// Profil livreur d'un compte (<see cref="AppUser"/>, rôle Livreur) : 1 compte = 0..1 livreur.
/// Ne reçoit des missions que validé (<see cref="DriverStatus.Active"/>) et disponible, dans sa ville.
/// </summary>
public class Driver : BaseEntity
{
    public const int PhotoUrlMaxLength = 500;
    public const int RejectionReasonMaxLength = 300;

    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;

    /// <summary>Ville où il livre : missions des magasins de cette ville seulement.</summary>
    public Guid CityId { get; set; }
    public City City { get; set; } = null!;

    public VehicleType Vehicle { get; set; }

    /// <summary>Photo (visage bien visible), envoyée à l'étape 2.</summary>
    public string? PhotoUrl { get; set; }

    public DriverStatus Status { get; set; } = DriverStatus.Pending;

    public string? RejectionReason { get; set; }

    /// <summary>Interrupteur de l'écran Missions.</summary>
    public bool IsAvailable { get; set; }

    /// <summary>A accepté une mission pas encore remise.</summary>
    public bool IsOnMission { get; set; }

    /// <summary>Espèces encaissées (paiement à la livraison) à reverser à la plateforme (FCFA).</summary>
    public decimal CashToRemit { get; set; }

    /// <summary>Livraisons faites (compteur tenu à chaque remise).</summary>
    public int DeliveriesCount { get; set; }

    public DateTime? ValidatedAt { get; set; }

    /// <summary>Durée de livraison (min) : 25 au départ, puis moyenne automatique de ses dernières livraisons (récupérée → livrée).</summary>
    public int AverageDeliveryMinutes { get; set; } = Orders.DeliveryEstimate.DefaultDeliveryMinutes;

    public List<DriverDocument> Documents { get; set; } = [];
}

/// <summary>CNI, permis, carte grise : fichier privé, visible seulement par l'admin. Supprimé avec le livreur.</summary>
public class DriverDocument : BaseEntity
{
    public Guid DriverId { get; set; }
    public Driver Driver { get; set; } = null!;

    public DriverDocumentType Type { get; set; }

    public string FileUrl { get; set; } = string.Empty;

    public DateTime SubmittedAt { get; set; }
}

/// <summary>Espèces rendues par un livreur, reçues par un admin (page A3) : diminue ses espèces à reverser.</summary>
public class CashRemittance : BaseEntity
{
    public Guid DriverId { get; set; }
    public Driver Driver { get; set; } = null!;

    public decimal Amount { get; set; }

    public Guid ReceivedById { get; set; }
    public AppUser ReceivedBy { get; set; } = null!;

    public DateTime ReceivedAt { get; set; }
}

public class DriverConfiguration : IEntityTypeConfiguration<Driver>
{
    public void Configure(EntityTypeBuilder<Driver> builder)
    {
        builder.ToTable("drivers", t => t.HasCheckConstraint("ck_drivers_cash_to_remit", "cash_to_remit >= 0"));
        builder.HasIndex(d => d.UserId).IsUnique();
        builder.HasIndex(d => new { d.CityId, d.Status, d.IsAvailable }); // livreurs à qui proposer une mission
        builder.Property(d => d.PhotoUrl).HasMaxLength(Driver.PhotoUrlMaxLength);
        builder.Property(d => d.RejectionReason).HasMaxLength(Driver.RejectionReasonMaxLength);
        builder.Property(d => d.CashToRemit).HasPrecision(10, 0).HasDefaultValue(0m);
        builder.Property(d => d.AverageDeliveryMinutes).HasDefaultValue(Orders.DeliveryEstimate.DefaultDeliveryMinutes);
        builder.HasOne(d => d.User).WithOne().HasForeignKey<Driver>(d => d.UserId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(d => d.City).WithMany().HasForeignKey(d => d.CityId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(d => d.Documents).WithOne(doc => doc.Driver).HasForeignKey(doc => doc.DriverId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class DriverDocumentConfiguration : IEntityTypeConfiguration<DriverDocument>
{
    public void Configure(EntityTypeBuilder<DriverDocument> builder)
    {
        builder.ToTable("driver_documents");
        builder.Property(d => d.FileUrl).HasMaxLength(500).IsRequired();
        builder.HasIndex(d => new { d.DriverId, d.Type }).IsUnique(); // un document de chaque type (remplacé si renvoyé)
    }
}

public class CashRemittanceConfiguration : IEntityTypeConfiguration<CashRemittance>
{
    public void Configure(EntityTypeBuilder<CashRemittance> builder)
    {
        builder.ToTable("cash_remittances", t => t.HasCheckConstraint("ck_cash_remittances_amount_positive", "amount > 0"));
        builder.Property(r => r.Amount).HasPrecision(10, 0);
        builder.HasIndex(r => new { r.DriverId, r.ReceivedAt });
        builder.HasOne(r => r.Driver).WithMany().HasForeignKey(r => r.DriverId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.ReceivedBy).WithMany().HasForeignKey(r => r.ReceivedById).OnDelete(DeleteBehavior.Restrict);
    }
}
