using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>
/// Statut d'un magasin. Seul <see cref="Active"/> est visible des clients.
/// Pending → Active (validé) ou Rejected (motif). Active ⇄ Suspended. Un magasin refusé qui modifie son dossier repasse en Pending.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<StoreStatus>))]
public enum StoreStatus
{
    /// <summary>Inscrit, en attente de validation par un admin.</summary>
    Pending = 1,

    /// <summary>Validé : visible dans le catalogue.</summary>
    Active = 2,

    /// <summary>Refusé par un admin (motif visible par le magasin).</summary>
    Rejected = 3,

    /// <summary>Suspendu par un admin : retiré du catalogue.</summary>
    Suspended = 4
}
