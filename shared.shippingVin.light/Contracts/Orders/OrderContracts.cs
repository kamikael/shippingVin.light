using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>
/// Commande passée depuis le panier (écran 09). Ne contient aucun prix : sous-total, frais, total et commission
/// sont calculés par l'API à partir des prix en base. Un prix ajouté à la requête est ignoré.
/// </summary>
/// <param name="CityId">
/// Ville de livraison : celle affichée dans l'app (le client peut commander dans une autre ville que sa ville par défaut,
/// qui ne change pas). Le magasin doit y vendre ; elle donne les frais et la zone de livraison. Non enregistrée :
/// les frais sont copiés sur la commande.
/// </param>
public sealed record CreateOrderRequest(
    Guid StoreId,
    Guid CityId,
    IReadOnlyList<OrderLineRequest> Lines,
    PaymentMethod PaymentMethod,
    DeliveryAddressRequest Delivery);

public sealed record OrderLineRequest(Guid ProductId, int Quantity);

/// <summary>
/// Adresse de livraison, copiée sur la commande. Position GPS facultative (sans GPS ou permission refusée),
/// mais alors le repère est obligatoire.
/// </summary>
/// <param name="Landmark">Repère / indications : « face pharmacie du Rond-point, portail bleu ».</param>
/// <param name="Phone">Téléphone à appeler par le livreur.</param>
public sealed record DeliveryAddressRequest(double? Latitude, double? Longitude, string? Landmark, string Phone);

/// <summary>
/// « Me localiser » depuis le suivi (écran 11b) : position et repère indiqués ou corrigés après la commande.
/// Mêmes règles qu'à la création (sans GPS : repère obligatoire). Le téléphone de contact ne change pas.
/// </summary>
public sealed record UpdateDeliveryLocationRequest(double? Latitude, double? Longitude, string? Landmark);

/// <summary>
/// Repère envoyé au livreur, composé par l'app : lieu trouvé par « Me localiser » (« Akwa, près de la rue Joss »)
/// et précisions du client (« portail bleu, 2e étage »).
/// </summary>
public static class DeliveryLandmark
{
    /// <summary>Taille de la colonne de la commande.</summary>
    public const int MaxLength = 250;

    /// <summary>Précisions saisies par le client (le lieu trouvé prend le reste).</summary>
    public const int DetailsMaxLength = 150;

    private const string Separator = " — ";

    /// <summary>« Akwa, près de la rue Joss — portail bleu » ; null si rien n'est connu. Le lieu est raccourci si besoin.</summary>
    public static string? Compose(string? place, string? details)
    {
        place = string.IsNullOrWhiteSpace(place) ? null : place.Trim();
        details = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        if (details?.Length > DetailsMaxLength)
        {
            details = details[..DetailsMaxLength];
        }

        if (place is null)
        {
            return details;
        }

        if (details is null)
        {
            return place.Length > MaxLength ? place[..MaxLength] : place;
        }

        var room = MaxLength - Separator.Length - details.Length;
        return $"{(place.Length > room ? place[..room] : place)}{Separator}{details}";
    }
}

public sealed record CancelOrderRequest(string? Reason);

public sealed record OrderLineResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record DeliveryAddressResponse(double? Latitude, double? Longitude, string? Landmark, string Phone);

/// <summary>
/// Détail d'une commande, vu par son client (écrans 08b et suivi). Une commande = un panier, identifié par sa
/// <paramref name="Reference"/> (« BX-1048 ») ; chaque ligne est un produit commandé.
/// </summary>
/// <param name="CanCancel">Le client peut encore annuler (avant paiement).</param>
/// <param name="CanChangeLocation">Le client peut encore indiquer où le livrer (« Me localiser », écran 11b).</param>
public sealed record OrderResponse(
    string Reference,
    OrderStatus Status,
    Guid StoreId,
    string StoreName,
    PaymentMethod PaymentMethod,
    decimal Subtotal,
    decimal DeliveryFee,
    decimal Total,
    IReadOnlyList<OrderLineResponse> Lines,
    DeliveryAddressResponse Delivery,
    string? RejectionReason,
    DateTime CreatedAt,
    DateTime? StoreAcceptedAt,
    DateTime? DriverAcceptedAt,
    DateTime? PaidAt,
    DateTime? DeliveredAt,
    bool CanCancel,
    bool CanChangeLocation);

/// <summary>Ligne de la liste « Commandes » du client.</summary>
public sealed record OrderSummaryResponse(
    string Reference,
    OrderStatus Status,
    string StoreName,
    decimal Total,
    int ItemCount,
    DateTime CreatedAt);
