using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Payments;

/// <summary>
/// Une tentative de paiement d'une commande (plusieurs possibles : refus de l'opérateur, nouvel essai).
/// Le statut n'est confirmé que par l'agrégateur (webhook signé ou vérification), jamais par le client.
/// CreatedAt (BaseEntity) = date de la tentative.
/// </summary>
public class Payment : BaseEntity
{
    public const int PayerPhoneMaxLength = 20;
    public const int ProviderMaxLength = 30;
    public const int ProviderReferenceMaxLength = 100;
    public const int ErrorMessageMaxLength = 300;

    public Guid OrderId { get; set; }
    public Order Order { get; set; } = null!;

    public PaymentMethod Method { get; set; }

    /// <summary>Montant demandé : total de la commande (FCFA).</summary>
    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; } = PaymentStatus.AwaitingConfirmation;

    /// <summary>Numéro Mobile Money débité (E.164). Jamais journalisé en clair.</summary>
    public string? PayerPhone { get; set; }

    /// <summary>Agrégateur : « NotchPay ».</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary>Référence de la transaction chez l'agrégateur, unique : un webhook rejoué n'a qu'un seul effet.</summary>
    public string? ProviderReference { get; set; }

    public string? ErrorMessage { get; set; }

    /// <summary>Dernière réponse brute de l'agrégateur (JSON), pour le support.</summary>
    public string? RawResponse { get; set; }

    public DateTime? ConfirmedAt { get; set; }
    public DateTime? RefundedAt { get; set; }

    /// <summary>Administrateur qui a noté le remboursement.</summary>
    public Guid? RefundedById { get; set; }
    public AppUser? RefundedBy { get; set; }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments", t => t.HasCheckConstraint("ck_payments_amount_positive", "amount > 0"));

        builder.Property(p => p.Amount).HasPrecision(10, 0);
        builder.Property(p => p.Status).IsConcurrencyToken(); // deux résultats simultanés : un seul est appliqué
        builder.Property(p => p.PayerPhone).HasMaxLength(Payment.PayerPhoneMaxLength);
        builder.Property(p => p.Provider).HasMaxLength(Payment.ProviderMaxLength).IsRequired();
        builder.Property(p => p.ProviderReference).HasMaxLength(Payment.ProviderReferenceMaxLength);
        builder.Property(p => p.ErrorMessage).HasMaxLength(Payment.ErrorMessageMaxLength);
        builder.Property(p => p.RawResponse).HasColumnType("jsonb"); // SQLite : TEXT (SqliteAppDbContext)

        builder.HasIndex(p => p.ProviderReference).IsUnique(); // idempotence du webhook
        builder.HasIndex(p => new { p.Status, p.CreatedAt }); // vérification des paiements en attente

        builder.HasOne(p => p.Order).WithMany(o => o.Payments).HasForeignKey(p => p.OrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(p => p.RefundedBy).WithMany().HasForeignKey(p => p.RefundedById).OnDelete(DeleteBehavior.Restrict);
    }
}
