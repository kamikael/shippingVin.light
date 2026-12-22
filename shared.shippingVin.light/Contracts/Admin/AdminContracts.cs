namespace shared.shippingVin.light.Contracts.Admin;

/// <summary>Comptes en attente de validation : pastilles de la barre latérale du back office.</summary>
/// <param name="Stores">Magasins en attente (statut Pending).</param>
/// <param name="Drivers">Livreurs en attente. Toujours 0 tant que l'Epic Livreurs n'est pas livré.</param>
/// <param name="Offers">Demandes d'offre de la semaine à valider (hors offres déjà terminées).</param>
public sealed record PendingCountsResponse(int Stores, int Drivers, int Offers = 0)
{
    public int Total => Stores + Drivers;
}
