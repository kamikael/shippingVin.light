using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Classe d'association commande – livreur : une ligne quand un livreur accepte la mission. Une commande peut avoir
/// plusieurs livraisons dans le temps (abandon, échec, reprise) mais une seule en cours.
/// </summary>
public class Delivery : IAuditable
{
    /// <summary>Étapes en cours (pas encore livrée, échouée ni abandonnée).</summary>
    public static readonly DeliveryStatus[] InProgress =
        [DeliveryStatus.Accepted, DeliveryStatus.AtStore, DeliveryStatus.PickedUp, DeliveryStatus.AtCustomer];

    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public Guid DriverId { get; set; }
    public Drivers.Driver Driver { get; set; } = null!;

    public DeliveryStatus Status { get; set; } = DeliveryStatus.Accepted;

    /// <summary>Gain du livreur (FCFA) : les frais de livraison de la commande.</summary>
    public decimal DriverEarning { get; set; }

    /// <summary>Espèces à encaisser auprès du client (paiement à la livraison) ; null pour Mobile Money.</summary>
    public decimal? CashToCollect { get; set; }

    public bool CashCollected { get; set; }

    /// <summary>« J'ai vérifié la pièce : le client est majeur » (preuve en cas de contrôle, avec DriverId et DeliveredAt).</summary>
    public bool AgeVerified { get; set; }

    /// <summary>Pièce présentée au contrôle d'âge.</summary>
    public IdDocumentType? IdDocument { get; set; }

    public DeliveryFailureReason? FailureReason { get; set; }

    public DateTime AcceptedAt { get; set; }
    public DateTime? PickedUpAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public DateTime? FailedAt { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public bool IsInProgress => InProgress.Contains(Status);
}

public class DeliveryConfiguration : IEntityTypeConfiguration<Delivery>
{
    public void Configure(EntityTypeBuilder<Delivery> builder)
    {
        builder.ToTable("deliveries");
        builder.HasKey(d => new { d.OrderId, d.DriverId });
        builder.Property(d => d.DriverEarning).HasPrecision(10, 0);
        builder.Property(d => d.CashToCollect).HasPrecision(10, 0);
        builder.HasIndex(d => d.Status);
        builder.HasIndex(d => new { d.DriverId, d.Status }); // missions en cours / du jour d'un livreur

        // Une seule livraison en cours par commande (statuts 1 à 4).
        builder.HasIndex(d => d.OrderId).IsUnique().HasFilter("status < 5").HasDatabaseName("ix_deliveries_order_in_progress");

        builder.HasOne(d => d.Order).WithMany(o => o.Deliveries).HasForeignKey(d => d.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(d => d.Driver).WithMany().HasForeignKey(d => d.DriverId).OnDelete(DeleteBehavior.Restrict);
    }
}
