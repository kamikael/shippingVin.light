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

    /// <summary>« Mes adresses » (depuis le Profil) et formulaire d'adresse (paramètre : l'adresse à modifier).</summary>
    public const string Addresses = "addresses";
    public const string AddressForm = "address-form";

    /// <summary>« Tout voir » de l'accueil : tous les magasins de la ville.</summary>
    public const string Stores = "stores";

    /// <summary>Écran 07 « Fiche produit » (paramètre : id du produit).</summary>
    public const string Product = "product";

    // Espace magasin
    public const string StoreProducts = "store-products";
    public const string StoreProductForm = "store-product-form";

    /// <summary>« Offre de la semaine » du magasin (depuis l'onglet Produits).</summary>
    public const string StoreOffer = "store-offer";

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
        Routing.RegisterRoute(Routes.Addresses, typeof(Pages.Addresses.AddressesPage));
        Routing.RegisterRoute(Routes.AddressForm, typeof(Pages.Addresses.AddressFormPage));
        Routing.RegisterRoute(Routes.Stores, typeof(Pages.Home.StoresPage));
        Routing.RegisterRoute(Routes.Product, typeof(Pages.Catalog.ProductPage));
        Routing.RegisterRoute(Routes.StoreProductForm, typeof(Pages.Store.StoreProductFormPage));
        Routing.RegisterRoute(Routes.StoreOffer, typeof(Pages.Store.StoreOfferPage));
    }
}
