namespace shared.shippingVin.light.Constants;

/// <summary>
/// Routes de l'API, partagées entre l'API (attributs [Route]/[HttpGet]…) et les clients (mobile, admin).
/// Les constantes sont des gabarits de route ; les méthodes construisent l'URL concrète côté client.
/// </summary>
public static class ApiRoutes
{
    public const string Root = "api/v1";

    /// <summary>Authentification et compte courant.</summary>
    public static class Auth
    {
        public const string Base = Root + "/auth";
        public const string Register = Base + "/register";
        public const string Login = Base + "/login";
        public const string Refresh = Base + "/refresh";
        public const string Logout = Base + "/logout";
        public const string Me = Base + "/me";
        public const string MyCity = Me + "/city";
    }

    /// <summary>Envoi de fichiers (POST sur Base) et lecture des documents privés.</summary>
    public static class Files
    {
        public const string Base = Root + "/files";
        public const string Private = Base + "/private/{id}";

        public static string PrivateFor(string id) => $"{Base}/private/{id}";
    }

    /// <summary>Villes actives (choix de la ville côté client, écran 04).</summary>
    public static class Cities
    {
        public const string Base = Root + "/cities";
    }

    /// <summary>Appareils de l'utilisateur connecté (jetons des notifications push).</summary>
    public static class Devices
    {
        public const string Base = Root + "/devices";
        public const string ByToken = Base + "/{token}";
    }

    /// <summary>Contact du support (« Aide et réclamations » du Profil).</summary>
    public static class Support
    {
        public const string Base = Root + "/support";
    }

    /// <summary>Catégories de produits actives (filtres de l'écran 06).</summary>
    public static class Categories
    {
        public const string Base = Root + "/categories";
    }

    /// <summary>Catalogue côté client (consultation sans compte) : magasins d'une ville, leurs produits, fiche produit.</summary>
    public static class Catalog
    {
        public const string Base = Root + "/catalog";
        public const string Stores = Base + "/stores";
        public const string StoreById = Stores + "/{id}";
        public const string StoreProducts = StoreById + "/products";
        public const string Products = Base + "/products";
        public const string ProductById = Products + "/{id}";

        /// <summary>Recherche magasins + produits d'une ville (accueil).</summary>
        public const string Search = Base + "/search";

        /// <summary>Offres en cours des magasins d'une ville (carrousel « Offres de la semaine » de l'accueil).</summary>
        public const string Offers = Base + "/offers";

        public static string StoreFor(Guid id) => $"{Stores}/{id}";
        public static string StoreProductsFor(Guid id) => $"{Stores}/{id}/products";
        public static string ProductFor(Guid id) => $"{Products}/{id}";
    }

    /// <summary>Commandes du client connecté (création : POST sur Base).</summary>
    public static class Orders
    {
        public const string Base = Root + "/orders";
        public const string Mine = Base + "/mine";
        /// <summary>Une commande est identifiée par sa référence (« BX-1048 »).</summary>
        public const string ById = Base + "/{reference}";
        public const string Cancel = ById + "/cancel";
        public const string Location = ById + "/location";
        public const string PaymentMethod = ById + "/payment-method";

        /// <summary>Reçu (client de la commande, son magasin, admin).</summary>
        public const string Receipt = ById + "/receipt";

        public static string For(string reference) => $"{Base}/{reference}";
        public static string CancelFor(string reference) => $"{Base}/{reference}/cancel";
        public static string LocationFor(string reference) => $"{Base}/{reference}/location";
        public static string PaymentMethodFor(string reference) => $"{Base}/{reference}/payment-method";
        public static string ReceiptFor(string reference) => $"{Base}/{reference}/receipt";
    }

    /// <summary>Paiement Mobile Money et retours des opérateurs.</summary>
    public static class Payments
    {
        public const string Base = Root + "/payments";
        /// <summary>« Payer maintenant » d'une commande, identifiée par sa référence (« BX-1048 »).</summary>
        public const string Initiate = Root + "/orders/{reference}/pay";
        public const string Webhook = Base + "/webhooks/{provider}";

        /// <summary>Moyens de paiement activés (écran 09).</summary>
        public const string Methods = Base + "/methods";

        public static string InitiateFor(string reference) => $"{Root}/orders/{reference}/pay";
    }

    /// <summary>Espace magasin : inscription, profil, horaires, documents, commandes et catalogue du magasin connecté.</summary>
    public static class StoreSpace
    {
        public const string Base = Root + "/store";
        public const string Register = Base + "/register";
        public const string Me = Base + "/me";
        public const string OpeningHours = Me + "/opening-hours";
        public const string AcceptingOrders = Me + "/accepting-orders";
        public const string Documents = Me + "/documents";
        public const string Orders = Base + "/orders";
        /// <summary>Une commande est identifiée par sa référence (« BX-1048 »).</summary>
        public const string OrderById = Orders + "/{reference}";
        public const string AcceptOrder = OrderById + "/accept";
        public const string RejectOrder = OrderById + "/reject";
        public const string OrderReady = OrderById + "/ready";
        public const string Products = Me + "/products";
        public const string ProductById = Products + "/{id}";
        public const string ProductStock = ProductById + "/stock";
        public const string ProductActive = ProductById + "/active";
        public const string ProductPhotos = ProductById + "/photos";
        public const string ProductPhotoById = ProductPhotos + "/{photoId}";
        public const string ProductPhotosOrder = ProductPhotos + "/order";
        public const string Stats = Base + "/stats";

        /// <summary>Accueil du magasin : tuiles du jour et commandes « À accepter maintenant ».</summary>
        public const string Dashboard = Base + "/dashboard";

        /// <summary>Offre de la semaine du magasin connecté (GET, PUT pour créer ou remplacer, DELETE pour retirer).</summary>
        public const string Offer = Me + "/offer";

        public static string AcceptOrderFor(string reference) => $"{Orders}/{reference}/accept";
        public static string RejectOrderFor(string reference) => $"{Orders}/{reference}/reject";
        public static string OrderReadyFor(string reference) => $"{Orders}/{reference}/ready";
        public static string ProductFor(Guid id) => $"{Products}/{id}";
    }

    /// <summary>Espace livreur : disponibilité, missions, position GPS.</summary>
    public static class DriverSpace
    {
        public const string Base = Root + "/driver";

        /// <summary>« Devenir livreur » (anonyme) : compte livreur en attente de validation.</summary>
        public const string Register = Base + "/register";
        public const string Me = Base + "/me";
        public const string Documents = Me + "/documents";
        public const string Photo = Me + "/photo";

        /// <summary>Tuiles « Livrées aujourd'hui » et « Espèces à reverser ».</summary>
        public const string Summary = Me + "/summary";

        /// <summary>Interrupteur de l'écran Missions.</summary>
        public const string Availability = Me + "/availability";
        public const string Location = Base + "/location";
        /// <summary>Missions proposées, en cours et du jour ; une mission est identifiée par la référence de la commande.</summary>
        public const string Missions = Me + "/missions";
        public const string MissionById = Missions + "/{reference}";
        public const string AcceptMission = MissionById + "/accept";

        /// <summary>« Je ne peux plus faire cette mission » (avant la récupération) : reproposée aux autres livreurs.</summary>
        public const string AbandonMission = MissionById + "/abandon";

        /// <summary>« J'ai récupéré la commande ».</summary>
        public const string PickUp = MissionById + "/pickup";
        /// <summary>« Confirmer la remise » (contrôle d'âge obligatoire).</summary>
        public const string Deliver = MissionById + "/deliver";

        /// <summary>« Signaler un échec de livraison ».</summary>
        public const string Fail = MissionById + "/fail";
        public const string Earnings = Base + "/earnings";

        public static string MissionFor(string reference) => $"{Missions}/{reference}";
        public static string AcceptMissionFor(string reference) => $"{Missions}/{reference}/accept";
        public static string PickUpFor(string reference) => $"{Missions}/{reference}/pickup";
        public static string DeliverFor(string reference) => $"{Missions}/{reference}/deliver";
        public static string FailFor(string reference) => $"{Missions}/{reference}/fail";
        public static string AbandonFor(string reference) => $"{Missions}/{reference}/abandon";
    }

    /// <summary>Back office.</summary>
    public static class Admin
    {
        public const string Base = Root + "/admin";
        public const string Dashboard = Base + "/dashboard";
        public const string PendingCounts = Base + "/pending-counts";

        public const string Stores = Base + "/stores";
        public const string StoreById = Stores + "/{id}";
        public const string ApproveStore = StoreById + "/approve";
        public const string RejectStore = StoreById + "/reject";
        public const string SuspendStore = StoreById + "/suspend";
        public const string ReactivateStore = StoreById + "/reactivate";

        public const string Drivers = Base + "/drivers";
        public const string DriverById = Drivers + "/{id}";
        public const string ApproveDriver = DriverById + "/approve";
        public const string RejectDriver = DriverById + "/reject";
        public const string SuspendDriver = DriverById + "/suspend";
        public const string ReactivateDriver = DriverById + "/reactivate";

        /// <summary>« Noter une remise d'espèces » (page A3).</summary>
        public const string DriverCashRemittances = DriverById + "/cash-remittances";

        public const string Orders = Base + "/orders";
        /// <summary>Une commande est identifiée par sa référence (« BX-1048 »).</summary>
        public const string OrderById = Orders + "/{reference}";

        /// <summary>Paiements : « Marquer comme remboursée » (après le remboursement chez l'agrégateur).</summary>
        public const string Payments = Base + "/payments";
        public const string RefundPayment = Payments + "/{id}/refund";

        public const string Customers = Base + "/customers";

        /// <summary>Clients signalés (page A5).</summary>
        public const string CustomerReports = Customers + "/reports";
        public const string CustomerById = Customers + "/{id}";
        public const string SuspendCustomer = CustomerById + "/suspend";
        public const string ReactivateCustomer = CustomerById + "/reactivate";

        public const string Cities = Base + "/cities";
        public const string CityById = Cities + "/{id}";
        public const string Categories = Base + "/categories";
        public const string CategoryById = Categories + "/{id}";
        public const string CategoriesOrder = Categories + "/order";
        public const string Settings = Base + "/settings";

        /// <summary>Demandes d'offre de la semaine des magasins.</summary>
        public const string Offers = Base + "/offers";
        public const string ApproveOffer = Offers + "/{id}/approve";
        public const string RejectOffer = Offers + "/{id}/reject";

        public static string StoreFor(Guid id) => $"{Stores}/{id}";
        public static string ApproveStoreFor(Guid id) => $"{Stores}/{id}/approve";
        public static string RejectStoreFor(Guid id) => $"{Stores}/{id}/reject";
        public static string SuspendStoreFor(Guid id) => $"{Stores}/{id}/suspend";
        public static string ReactivateStoreFor(Guid id) => $"{Stores}/{id}/reactivate";

        public static string DriverFor(Guid id) => $"{Drivers}/{id}";
        public static string ApproveDriverFor(Guid id) => $"{Drivers}/{id}/approve";
        public static string RejectDriverFor(Guid id) => $"{Drivers}/{id}/reject";
        public static string SuspendDriverFor(Guid id) => $"{Drivers}/{id}/suspend";
        public static string ReactivateDriverFor(Guid id) => $"{Drivers}/{id}/reactivate";

        public static string OrderFor(Guid id) => $"{Orders}/{id}";
        public static string RefundPaymentFor(Guid id) => $"{Payments}/{id}/refund";

        public static string CustomerFor(Guid id) => $"{Customers}/{id}";
        public static string SuspendCustomerFor(Guid id) => $"{Customers}/{id}/suspend";
        public static string ReactivateCustomerFor(Guid id) => $"{Customers}/{id}/reactivate";

        public static string CityFor(Guid id) => $"{Cities}/{id}";
        public static string ApproveOfferFor(Guid id) => $"{Offers}/{id}/approve";
        public static string RejectOfferFor(Guid id) => $"{Offers}/{id}/reject";
        public static string CategoryFor(Guid id) => $"{Categories}/{id}";
    }
}
