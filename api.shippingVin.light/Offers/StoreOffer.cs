using api.shippingVin.light.Data;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Contracts.Offers;

namespace api.shippingVin.light.Offers;

/// <summary>
/// Offre de la semaine d'un magasin (« -15 % sur les champagnes »), visible sur l'accueil des clients de sa ville
/// jusqu'à <see cref="EndsOn"/> inclus. Une seule par magasin : en enregistrer une nouvelle remplace l'ancienne.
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
}

public class StoreOfferConfiguration : IEntityTypeConfiguration<StoreOffer>
{
    public void Configure(EntityTypeBuilder<StoreOffer> builder)
    {
        builder.ToTable("store_offers");
        builder.Property(o => o.Title).HasMaxLength(StoreOfferRules.TitleMaxLength).IsRequired();
        builder.Property(o => o.Details).HasMaxLength(StoreOfferRules.DetailsMaxLength);

        builder.HasOne(o => o.Store).WithOne().HasForeignKey<StoreOffer>(o => o.StoreId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(o => o.StoreId, "ux_store_offers_store_id").IsUnique().HasDatabaseName("ux_store_offers_store_id");
        builder.HasIndex(o => o.EndsOn, "ix_store_offers_ends_on").HasDatabaseName("ix_store_offers_ends_on");
    }
}
