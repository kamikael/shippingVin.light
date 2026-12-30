namespace mobile.shippingVin.light;

/// <summary>Routes Shell de l'app. Racines (« // ») déclarées dans les Shells ; pages empilées enregistrées dans <see cref="RouteRegistry"/>.</summary>
public static class Routes
{
    // Accueil et connexion (AuthShell)
    public const string Welcome = "welcome";
    public const string OnboardingCity = "onboarding-city";
    public const string Login = "login";
    public const string Register = "register";

    /// <summary>Changement de ville depuis le Profil (page empilée).</summary>
    public const string ChangeCity = "change-city";


    /// <summary>« Tout voir » de l'accueil : tous les magasins de la ville.</summary>
    public const string Stores = "stores";

    /// <summary>Écran 07 « Fiche produit » (paramètre : id du produit).</summary>
    public const string Product = "product";

    // Commande (écrans 08b à 11), empilées sur l'onglet « Panier » ; paramètre : reference
    /// <summary>Écran 08b « Validation par le magasin et le livreur ».</summary>
    public const string OrderWaiting = "order-waiting";

    /// <summary>Écran 09 « Livraison et paiement ».</summary>
    public const string Checkout = "checkout";

    /// <summary>Écran 10 « Paiement Mobile Money ».</summary>
    public const string Payment = "payment";

    /// <summary>Écrans 11 / 11b « Suivi de commande ».</summary>
    public const string OrderTracking = "order-tracking";

    // Espace magasin
    /// <summary>« Détail d'une commande » (magasin) ; paramètre : reference.</summary>
    public const string StoreOrderDetail = "store-order";

    public const string StoreProducts = "store-products";
    public const string StoreProductForm = "store-product-form";

    /// <summary>« Offre de la semaine » du magasin (depuis l'onglet Produits).</summary>
    public const string StoreOffer = "store-offer";

    // Espace livreur ; paramètre : reference
    /// <summary>« Mission BX-1042 » : détail d'une mission proposée, puis étapes 1 et 2.</summary>
    public const string Mission = "mission";

    /// <summary>« Remise au client » (étape 3 sur 3) : contrôle d'âge, ou échec de livraison.</summary>
    public const string Handover = "mission-handover";

    /// <summary>Paramètre de <see cref="Login"/> : espace visé depuis les liens « Je suis livreur / un magasin ».</summary>
    public const string LoginSpaceParameter = "space";
}

/// <summary>Enregistrement unique (global) des pages empilées.</summary>
public static class RouteRegistry
{
    private static bool _registered;

    public static void RegisterOnce()
    {
        if (_registered)
        {
            return;
        }

        _registered = true;
        Routing.RegisterRoute(Routes.Login, typeof(Pages.Auth.LoginPage));
        Routing.RegisterRoute(Routes.Register, typeof(Pages.Auth.RegisterPage));
        Routing.RegisterRoute(Routes.ChangeCity, typeof(Pages.Auth.CityPage));
        Routing.RegisterRoute(Routes.Stores, typeof(Pages.Home.StoresPage));
        Routing.RegisterRoute(Routes.Product, typeof(Pages.Catalog.ProductPage));
        Routing.RegisterRoute(Routes.StoreProductForm, typeof(Pages.Store.StoreProductFormPage));
        Routing.RegisterRoute(Routes.StoreOffer, typeof(Pages.Store.StoreOfferPage));
        Routing.RegisterRoute(Routes.StoreOrderDetail, typeof(Pages.StoreOrders.StoreOrderDetailPage));
        Routing.RegisterRoute(Routes.OrderWaiting, typeof(Pages.Orders.OrderWaitingPage));
        Routing.RegisterRoute(Routes.Checkout, typeof(Pages.Orders.CheckoutPage));
        Routing.RegisterRoute(Routes.Payment, typeof(Pages.Orders.PaymentPage));
        Routing.RegisterRoute(Routes.OrderTracking, typeof(Pages.Orders.OrderTrackingPage));
        Routing.RegisterRoute(Routes.Mission, typeof(Pages.Driver.MissionPage));
        Routing.RegisterRoute(Routes.Handover, typeof(Pages.Driver.HandoverPage));
    }
}
