using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Offers;

/// <summary>
/// Offre de la semaine d'un magasin (« -15 % sur les champagnes »). Le magasin envoie une demande, l'admin la valide
/// ou la refuse avec un motif ; validée, elle s'affiche sur l'accueil des clients de sa ville jusqu'à <see cref="EndsOn"/>
/// inclus. Une seule par magasin : en envoyer une nouvelle remplace l'ancienne et repart en validation.
/// Texte libre : le prix réduit lui-même se règle sur les produits (prix promo).
/// </summary>
public class StoreOffer : BaseEntity
{
    public Guid StoreId { get; set; }
    public Store Store { get; set; } = null!;

    public string Title { get; set; } = string.Empty;

    public string? Details { get; set; }

    /// <summary>Dernier jour d'affichage, dans le fuseau de la ville du magasin.</summary>
    public DateOnly EndsOn { get; set; }

    public OfferStatus Status { get; set; } = OfferStatus.Pending;

    /// <summary>Dernier envoi de la demande par le magasin (UTC) : ordre d'examen dans le back office.</summary>
    public DateTime SubmittedAt { get; set; }

    /// <summary>Motif du dernier refus, visible par le magasin.</summary>
    public string? RejectionReason { get; set; }

    /// <summary>Décision de l'admin (validation ou refus) ; null tant que la demande attend.</summary>
    public DateTime? ReviewedAt { get; set; }

    public Guid? ReviewedById { get; set; }
    public AppUser? ReviewedBy { get; set; }
}

public class StoreOfferConfiguration : IEntityTypeConfiguration<StoreOffer>
{
    public void Configure(EntityTypeBuilder<StoreOffer> builder)
    {
        builder.ToTable("store_offers");
        builder.Property(o => o.Title).HasMaxLength(StoreOfferRules.TitleMaxLength).IsRequired();
        builder.Property(o => o.Details).HasMaxLength(StoreOfferRules.DetailsMaxLength);
        builder.Property(o => o.RejectionReason).HasMaxLength(StoreOfferRules.RejectionReasonMaxLength);
        builder.HasOne(o => o.ReviewedBy).WithMany().HasForeignKey(o => o.ReviewedById);
        builder.HasIndex(o => o.Status, "ix_store_offers_status").HasDatabaseName("ix_store_offers_status");

        builder.HasOne(o => o.Store).WithOne().HasForeignKey<StoreOffer>(o => o.StoreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => o.StoreId, "ux_store_offers_store_id").IsUnique().HasDatabaseName("ux_store_offers_store_id");
        builder.HasIndex(o => o.EndsOn, "ix_store_offers_ends_on").HasDatabaseName("ix_store_offers_ends_on");
    }
}
