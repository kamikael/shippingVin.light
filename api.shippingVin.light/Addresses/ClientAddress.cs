using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Contracts.Addresses;

namespace api.shippingVin.light.Addresses;

/// <summary>
/// Adresse enregistrée par un client (« Mes adresses »). Proposée à l'écran 09 ; à la commande, elle est
/// copiée sur la commande (position + repère) : modifier ou supprimer l'adresse ne change pas une commande passée.
/// </summary>
public class ClientAddress : BaseEntity
{
    public Guid ClientId { get; set; }
    public AppUser Client { get; set; } = null!;

    /// <summary>« Maison », « Bureau »…</summary>
    public string Label { get; set; } = string.Empty;

    public Guid CityId { get; set; }
    public City City { get; set; } = null!;

    public string District { get; set; } = string.Empty;

    /// <summary>Rue ou point de repère.</summary>
    public string Street { get; set; } = string.Empty;

    /// <summary>Précisions pour le livreur.</summary>
    public string? Details { get; set; }

    /// <summary>null : adresse sans position (le livreur appelle le client).</summary>
    public double? Latitude { get; set; }

    public double? Longitude { get; set; }

    /// <summary>Une seule adresse par défaut par client (index unique filtré).</summary>
    public bool IsDefault { get; set; }
}

public class ClientAddressConfiguration : IEntityTypeConfiguration<ClientAddress>
{
    public void Configure(EntityTypeBuilder<ClientAddress> builder)
    {
        builder.ToTable("client_addresses", t =>
            t.HasCheckConstraint("ck_client_addresses_position", "(latitude IS NULL) = (longitude IS NULL)"));

        builder.Property(a => a.Label).HasMaxLength(AddressText.LabelMaxLength).IsRequired();
        builder.Property(a => a.District).HasMaxLength(AddressText.DistrictMaxLength).IsRequired();
        builder.Property(a => a.Street).HasMaxLength(AddressText.StreetMaxLength).IsRequired();
        builder.Property(a => a.Details).HasMaxLength(AddressText.DetailsMaxLength);

        // Les adresses disparaissent avec le compte ; une ville utilisée par une adresse ne peut pas être supprimée.
        builder.HasOne(a => a.Client).WithMany().HasForeignKey(a => a.ClientId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(a => a.City).WithMany().HasForeignKey(a => a.CityId);

        // Deux index sur la même colonne : nommés, sinon EF n'en garde qu'un.
        builder.HasIndex(a => a.ClientId, "ix_client_addresses_client_id")
            .HasDatabaseName("ix_client_addresses_client_id");
        builder.HasIndex(a => a.ClientId, "ux_client_addresses_one_default")
            .HasDatabaseName("ux_client_addresses_one_default")
            .IsUnique()
            .HasFilter("is_default"); // PostgreSQL et SQLite : booléen seul comme condition
    }
}
