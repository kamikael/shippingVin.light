namespace api.shippingVin.light.Data;

/// <summary>
/// Classe de base de toutes les entités métier.
/// Id : Guid v7 (ordonné dans le temps, donc index B-tree efficaces), généré côté application.
/// Dates : UTC, renseignées automatiquement par <see cref="AppDbContext"/> à chaque SaveChanges.
/// </summary>
public abstract class BaseEntity : IAuditable
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public DateTime CreatedAt { get; set; }

    public DateTime UpdatedAt { get; set; }
}
