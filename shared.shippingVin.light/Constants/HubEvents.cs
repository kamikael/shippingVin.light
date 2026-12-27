namespace shared.shippingVin.light.Constants;

/// <summary>
/// Temps réel (SignalR) : chemin du hub, événements serveur → client,
/// méthodes client → serveur et noms des groupes.
/// </summary>
public static class HubEvents
{
    /// <summary>Chemin du hub, à passer à MapHub côté API et à HubConnectionBuilder côté clients.</summary>
    public const string HubPath = "/hubs/orders";

    // --- Serveur → client ---

    /// <summary>Changement de <c>OrderStatus</c> (client, magasin, livreur, admin).</summary>
    public const string OrderStatusChanged = nameof(OrderStatusChanged);

    /// <summary>Changement de <c>PaymentStatus</c> (ex. confirmation Mobile Money).</summary>
    public const string PaymentStatusChanged = nameof(PaymentStatusChanged);

    /// <summary>Anomalie de paiement à traiter (montant différent, paiement reçu sur une commande close) : admin.</summary>
    public const string PaymentAlert = nameof(PaymentAlert);

    /// <summary>Changement de <c>DeliveryStatus</c>.</summary>
    public const string DeliveryStatusChanged = nameof(DeliveryStatusChanged);

    /// <summary>Nouvelle commande à accepter (magasin).</summary>
    public const string NewOrder = nameof(NewOrder);

    /// <summary>Mission proposée aux livreurs disponibles de la ville.</summary>
    public const string MissionOffered = nameof(MissionOffered);

    /// <summary>Mission prise par un autre livreur ou annulée : la retirer de la liste.</summary>
    public const string MissionWithdrawn = nameof(MissionWithdrawn);

    /// <summary>Position du livreur pendant la livraison (client, admin).</summary>
    public const string DriverLocationUpdated = nameof(DriverLocationUpdated);

    /// <summary>Livreur inscrit, disponible / indisponible, validé, suspendu… (admin, page A3).</summary>
    public const string DriverChanged = nameof(DriverChanged);

    /// <summary>Compte magasin ou livreur en attente de validation (admin).</summary>
    public const string AccountPendingReview = nameof(AccountPendingReview);

    /// <summary>Stock d'un produit modifié (badge « Épuisé », plafond de quantité).</summary>
    public const string StockChanged = nameof(StockChanged);

    // --- Client → serveur ---

    public const string JoinOrder = nameof(JoinOrder);
    public const string LeaveOrder = nameof(LeaveOrder);
    public const string UpdateDriverLocation = nameof(UpdateDriverLocation);

    /// <summary>Noms des groupes SignalR.</summary>
    public static class Groups
    {
        public const string Admins = "admins";

        public static string Order(string reference) => $"order:{reference}";
        public static string Store(Guid storeId) => $"store:{storeId}";
        public static string Driver(Guid driverId) => $"driver:{driverId}";
        public static string User(Guid userId) => $"user:{userId}";

        /// <summary>Livreurs disponibles d'une ville (réception des missions).</summary>
        public static string CityDrivers(Guid cityId) => $"city-drivers:{cityId}";
    }
}
