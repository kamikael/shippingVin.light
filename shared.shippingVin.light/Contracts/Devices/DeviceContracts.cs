using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Contracts.Devices;

/// <summary>
/// Téléphone de l'utilisateur connecté, envoyé à chaque connexion et à chaque nouveau jeton FCM : les notifications
/// push partent vers tous ses appareils.
/// </summary>
/// <param name="FcmToken">Jeton Firebase Cloud Messaging du téléphone.</param>
/// <param name="AppVersion">Version de l'app (« 1.0 »), pour le support.</param>
public sealed record RegisterDeviceRequest(string FcmToken, DevicePlatform Platform, string? AppVersion);

/// <summary>
/// Données jointes à chaque notification push : l'app ouvre le bon écran quand l'utilisateur la touche.
/// Partagées entre l'API (envoi) et l'app (ouverture).
/// </summary>
public static class PushData
{
    /// <summary>Clé : genre de notification (voir les constantes ci-dessous).</summary>
    public const string Type = "type";

    /// <summary>Clé : identifiant de la commande (Guid).</summary>
    public const string OrderId = "orderId";

    /// <summary>Clé : référence de la commande (« BX-1042 »), pour ouvrir son écran.</summary>
    public const string Reference = "reference";

    /// <summary>Clé : état de la commande (OrderStatus), pour choisir l'écran (paiement à faire ou suivi).</summary>
    public const string Status = "status";

    /// <summary>Clé : moyen de paiement (PaymentMethod).</summary>
    public const string PaymentMethod = "paymentMethod";

    /// <summary>Client : suivi de sa commande.</summary>
    public const string ClientOrder = "client_order";

    /// <summary>Magasin : détail de la commande.</summary>
    public const string StoreOrder = "store_order";

    /// <summary>Livreur : mission (proposée ou en cours).</summary>
    public const string Mission = "mission";

    /// <summary>Magasin ou livreur : compte validé ou refusé (ouvre l'app sur son espace).</summary>
    public const string Account = "account";
}
