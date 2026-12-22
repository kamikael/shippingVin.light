using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>
/// Statut d'une demande d'offre de la semaine. Seule <see cref="Approved"/> s'affiche chez les clients (jusqu'à sa date de fin).
/// Le magasin envoie (Pending) → l'admin valide (Approved) ou refuse avec un motif (Rejected).
/// Toute modification par le magasin renvoie l'offre en Pending.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<OfferStatus>))]
public enum OfferStatus
{
    /// <summary>Envoyée par le magasin, en attente de l'admin.</summary>
    Pending = 1,

    /// <summary>Validée par l'admin : visible sur l'accueil des clients jusqu'à sa date de fin.</summary>
    Approved = 2,

    /// <summary>Refusée par l'admin (motif visible par le magasin).</summary>
    Rejected = 3,
}
