namespace shared.shippingVin.light.Contracts.Admin;

/// <summary>Comptes en attente de validation : pastilles de la barre latérale du back office.</summary>
/// <param name="Stores">Magasins en attente (statut Pending).</param>
/// <param name="Drivers">Livreurs en attente. Toujours 0 tant que l'Epic Livreurs n'est pas livré.</param>
public sealed record PendingCountsResponse(int Stores, int Drivers)
{
    public int Total => Stores + Drivers;
}
