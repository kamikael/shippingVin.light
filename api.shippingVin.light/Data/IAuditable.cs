namespace api.shippingVin.light.Data;

/// <summary>
/// Entité horodatée : CreatedAt / UpdatedAt (UTC) remplis par <see cref="AppDbContext"/> à chaque SaveChanges.
/// Implémentée par <see cref="BaseEntity"/> et par les entités qui ne peuvent pas en hériter (Identity).
/// </summary>
public interface IAuditable
{
    DateTime CreatedAt { get; set; }

    DateTime UpdatedAt { get; set; }
}
