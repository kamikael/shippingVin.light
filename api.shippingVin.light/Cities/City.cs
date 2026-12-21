using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Geo;

namespace api.shippingVin.light.Cities;

/// <summary>Ville desservie (pas de quartier : le client choisit seulement sa ville). Réglée par l'admin (écran A6).</summary>
public class City : BaseEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>Code pays ISO 3166-1 alpha-2 (« CM »).</summary>
    public string CountryCode { get; set; } = "CM";

    /// <summary>Fuseau IANA, utilisé pour les horaires des magasins (« Africa/Douala »).</summary>
    public string TimeZoneId { get; set; } = "Africa/Douala";

    /// <summary>Frais de livraison en FCFA, sans décimales.</summary>
    public decimal DeliveryFee { get; set; }

    public CityStatus Status { get; set; } = CityStatus.ComingSoon;

    /// <summary>Centre de la ville, pour la carte.</summary>
    public double Latitude { get; set; }

    public double Longitude { get; set; }

    /// <summary>
    /// Zone de livraison : cercle de ce rayon (km) autour du centre. Une position de livraison (adresse enregistrée,
    /// épingle de la commande) hors de la zone est refusée.
    /// </summary>
    public int DeliveryRadiusKm { get; set; } = DeliveryZone.DefaultRadiusKm;

    public bool ContainsPosition(double latitude, double longitude) =>
        DeliveryZone.Contains(Latitude, Longitude, DeliveryRadiusKm, latitude, longitude);
}

public class CityConfiguration : IEntityTypeConfiguration<City>
{
    public static readonly Guid DoualaId = Guid.Parse("0193b6a0-0000-7000-8000-0000000000c1");
    public static readonly Guid YaoundeId = Guid.Parse("0193b6a0-0000-7000-8000-0000000000c2");

    public void Configure(EntityTypeBuilder<City> builder)
    {
        builder.ToTable("cities");
        builder.Property(c => c.Name).HasMaxLength(80).IsRequired();
        builder.Property(c => c.CountryCode).HasMaxLength(2).IsFixedLength().IsRequired();
        builder.Property(c => c.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(c => c.DeliveryFee).HasPrecision(10, 0);
        builder.HasIndex(c => new { c.CountryCode, c.Name }).IsUnique();
        builder.HasIndex(c => c.Status);
        builder.ToTable(t => t.HasCheckConstraint("ck_cities_delivery_radius", $"delivery_radius_km BETWEEN {DeliveryZone.MinRadiusKm} AND {DeliveryZone.MaxRadiusKm}"));

        var seededAt = new DateTime(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);
        builder.HasData(
            new City
            {
                Id = DoualaId, Name = "Douala", Status = CityStatus.Active, DeliveryFee = 1000,
                Latitude = 4.0511, Longitude = 9.7679, CreatedAt = seededAt, UpdatedAt = seededAt
            },
            new City
            {
                Id = YaoundeId, Name = "Yaoundé", Status = CityStatus.Active, DeliveryFee = 1000,
                Latitude = 3.8480, Longitude = 11.5021, CreatedAt = seededAt, UpdatedAt = seededAt
            });
    }
}
