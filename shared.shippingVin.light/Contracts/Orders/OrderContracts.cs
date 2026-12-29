using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>
/// Commande passée depuis le panier (écran 09). Ne contient aucun prix : sous-total, frais, total et commission
/// sont calculés par l'API à partir des prix en base. Un prix ajouté à la requête est ignoré.
/// </summary>
/// <remarks>
/// La livraison se fait dans la ville du magasin (frais et zone), même si le client a une autre ville par défaut :
/// celle-ci ne change pas.
/// </remarks>
public sealed record CreateOrderRequest(
    Guid StoreId,
    IReadOnlyList<OrderLineRequest> Lines,
    PaymentMethod PaymentMethod,
    DeliveryAddressRequest Delivery);

public sealed record OrderLineRequest(Guid ProductId, int Quantity);

/// <summary>
/// Livraison, copiée sur la commande. À la création (écran 08), seul le téléphone est obligatoire : position et repère
/// sont indiqués ensuite (écran 09 ou suivi 11b, <see cref="UpdateDeliveryLocationRequest"/>).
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

/// <summary>Refus d'une commande par le magasin. <paramref name="Details"/> : obligatoire pour « Autre ».</summary>
public sealed record RejectOrderRequest(OrderRejectionReason Reason, string? Details);

/// <summary>
/// Changement du moyen de paiement tant que la commande n'est pas payée : Mobile Money ↔ paiement à la livraison.
/// En attente de paiement, passer à la livraison envoie directement la commande en préparation.
/// </summary>
public sealed record ChangePaymentMethodRequest(PaymentMethod PaymentMethod);

public sealed record OrderLineResponse(Guid ProductId, string ProductName, decimal UnitPrice, int Quantity, decimal LineTotal);

public sealed record DeliveryAddressResponse(double? Latitude, double? Longitude, string? Landmark, string Phone);

/// <summary>
/// Détail d'une commande, vu par son client (écrans 08b et suivi). Une commande = un panier, identifié par sa
/// <paramref name="Reference"/> (« BX-1048 ») ; chaque ligne est un produit commandé.
/// </summary>
/// <param name="CanCancel">Le client peut encore annuler (avant paiement).</param>
/// <param name="CanChangeLocation">Le client peut encore indiquer où le livrer (« Me localiser », écran 11b).</param>
/// <param name="CanPay">« Payer maintenant » : seulement quand le magasin ET un livreur ont accepté (Mobile Money).</param>
/// <param name="CanChangePaymentMethod">Le client peut encore passer de Mobile Money à la livraison (ou inversement).</param>
/// <param name="SuggestOrderElsewhere">Refusée ou expirée : proposer « Commander ailleurs ».</param>
/// <param name="PaymentStatus">Où en est le paiement (à venir, payé, annulé…).</param>
/// <param name="DeliveryStatus">Étape de la livraison, dès que le magasin a accepté ; null avant.</param>
/// <param name="History">Étapes passées, de la plus ancienne à la plus récente.</param>
/// <param name="Driver">Livreur de la commande ; null tant qu'aucun livreur n'est connu.</param>
/// <param name="EstimatedDeliveryFrom">
/// « Livraison estimée 18 h 40 – 18 h 50 » (début, UTC) : plage de 10 min recalculée à « J'ai récupéré la commande ». Null tant
/// que la commande n'est pas payée (Mobile Money) ou acceptée par un livreur (paiement à la livraison), et une fois terminée.
/// </param>
/// <param name="EstimatedDeliveryTo">Fin de la plage (début + 10 min).</param>
public sealed record OrderResponse(
    string Reference,
    OrderStatus Status,
    Guid StoreId,
    string StoreName,
    string StorePhone,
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
    bool CanChangeLocation,
    bool CanPay,
    bool CanChangePaymentMethod,
    bool SuggestOrderElsewhere,
    PaymentStatus PaymentStatus,
    DeliveryStatus? DeliveryStatus,
    IReadOnlyList<OrderHistoryStepResponse> History,
    OrderDriverResponse? Driver,
    DateTime? EstimatedDeliveryFrom = null,
    DateTime? EstimatedDeliveryTo = null);

/// <summary>
/// Reçu d'une commande payée ou livrée (écran 11c). Montants identiques à ceux de la commande.
/// </summary>
/// <param name="OrderedAt">Date de la commande.</param>
/// <param name="PaidAt">Paiement Mobile Money confirmé, ou remise au client pour le paiement à la livraison.</param>
/// <param name="TransactionReference">Référence de la transaction Mobile Money ; null pour le paiement à la livraison.</param>
public sealed record OrderReceiptResponse(
    string Reference,
    DateTime OrderedAt,
    string StoreName,
    string StoreAddress,
    IReadOnlyList<OrderLineResponse> Lines,
    decimal Subtotal,
    decimal DeliveryFee,
    decimal Total,
    PaymentMethod PaymentMethod,
    DateTime PaidAt,
    string? TransactionReference);

/// <summary>Une étape de l'historique : statut atteint, son libellé (<see cref="OrderStatusLabels"/>) et quand.</summary>
public sealed record OrderHistoryStepResponse(OrderStatus Status, string Label, DateTime At);

/// <summary>Livreur de la commande, à appeler pendant la livraison.</summary>
public sealed record OrderDriverResponse(string FullName, string PhoneNumber);

/// <summary>Ligne de « Mes commandes » (sections En cours / Terminées).</summary>
/// <param name="RejectionReason">Motif du magasin quand il a refusé.</param>
/// <param name="Refund">Remboursement d'un paiement Mobile Money : à faire (RefundPending) ou fait (Refunded) ; null sinon.</param>
public sealed record OrderSummaryResponse(
    string Reference,
    OrderStatus Status,
    string StoreName,
    decimal Total,
    int ItemCount,
    DateTime CreatedAt,
    PaymentMethod PaymentMethod = PaymentMethod.CashOnDelivery,
    string? RejectionReason = null,
    PaymentStatus? Refund = null);
