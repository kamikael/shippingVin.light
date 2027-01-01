using Microsoft.Extensions.Logging;
using CommunityToolkit.Maui;
using mobile.shippingVin.light.Pages;
using mobile.shippingVin.light.Pages.Home;
using mobile.shippingVin.light.Pages.Auth;
using mobile.shippingVin.light.Pages.Store;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Api;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Cart;
using mobile.shippingVin.light.Services.Diagnostics;
using mobile.shippingVin.light.Services.Location;
using mobile.shippingVin.light.Services.Navigation;
using mobile.shippingVin.light.Services.Photos;
using mobile.shippingVin.light.Shells;
using mobile.shippingVin.light.ViewModels;
using mobile.shippingVin.light.ViewModels.Home;
using mobile.shippingVin.light.ViewModels.Auth;
using mobile.shippingVin.light.ViewModels.Store;

namespace mobile.shippingVin.light;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseCrashReporting() // Firebase Crashlytics (Android, iOS) si la configuration Firebase est présente
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("Montserrat-Regular.ttf", "MontserratRegular");
                fonts.AddFont("Montserrat-Medium.ttf", "MontserratMedium");
                fonts.AddFont("Montserrat-SemiBold.ttf", "MontserratSemiBold");
                fonts.AddFont("Montserrat-Bold.ttf", "MontserratBold");
                fonts.AddFont("Montserrat-ExtraBold.ttf", "MontserratExtraBold");
                fonts.AddFont("PlayfairDisplay-SemiBold.ttf", "PlayfairSemiBold");
                fonts.AddFont("PlayfairDisplay-Bold.ttf", "PlayfairBold");
            });

        var services = builder.Services;

        // Plateforme
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(Connectivity.Current);
        services.AddSingleton(SecureStorage.Default);
        services.AddSingleton(MediaPicker.Default);
        services.AddSingleton(Geolocation.Default);
        services.AddSingleton(Geocoding.Default);

        // Services
        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddSingleton<IApiErrorPresenter, ApiErrorPresenter>();
        services.AddBoitExpressApi();
        services.AddSingleton<IPhotoPicker, PhotoPicker>();
        services.AddSingleton<IPhotoUploader, PhotoUploader>();
        services.AddSingleton<ILocationService, LocationService>();
        services.AddSingleton<mobile.shippingVin.light.Services.Driver.MissionOutbox>(); // remises et échecs gardés hors réseau
        services.AddSingleton<mobile.shippingVin.light.Services.Theme.ThemeService>(); // Profil › Apparence (clair / sombre)
        services.AddSingleton<mobile.shippingVin.light.Services.Push.PushNotificationService>(); // notifications push (SHIP-64)

        // Déconnexion : données locales à effacer (le panier ajoutera la sienne).
        services.AddSingleton<ISignOutCleanup, CacheDirectoryCleanup>();

        // Compteur du panier (onglet « Panier (2) »), remis à zéro à la déconnexion
        services.AddSingleton<CartState>();
        services.AddSingleton(Preferences.Default);
        services.AddSingleton<CartService>();
        services.AddSingleton<ISignOutCleanup>(sp => sp.GetRequiredService<CartService>());
        services.AddSingleton<mobile.shippingVin.light.Services.Catalog.BrowseCityState>();
        services.AddSingleton<ISignOutCleanup>(sp => sp.GetRequiredService<mobile.shippingVin.light.Services.Catalog.BrowseCityState>());

        // Navigation : un Shell par espace, choisi selon le rôle du JWT (pages et ViewModels transitoires)
        services.AddSingleton<AppNavigator>();
        services.AddTransient<AuthShell>();
        services.AddTransient<ClientShell>();
        services.AddTransient<DriverShell>();
        services.AddTransient<StoreShell>();
        services.AddSingleton<ConnectivityBannerViewModel>();
        services.AddTransient<StartupPage>();

        // Accueil, connexion, inscription, ville (écrans 01 à 04) et profil
        services.AddTransient<WelcomePage>();
        services.AddTransient<WelcomeViewModel>();
        services.AddTransient<LoginPage>();
        services.AddTransient<LoginViewModel>();
        services.AddTransient<RegisterPage>();
        services.AddTransient<RegisterViewModel>();
        services.AddTransient<CityPage>();
        services.AddTransient<CityViewModel>();
        services.AddTransient<ProfilePage>();
        services.AddTransient<ProfileViewModel>();

        // Accueil client (écran 05) et « Tout voir »
        services.AddTransient<HomePage>();
        services.AddTransient<HomeViewModel>();
        services.AddTransient<StoresPage>();
        services.AddTransient<StoresViewModel>();

        // Adresses du client (« Mes adresses », « Nouvelle adresse »)

        // Bloc « Me localiser » + précisions des écrans 09 et 11b (une instance par écran)
        services.AddTransient<mobile.shippingVin.light.ViewModels.Delivery.DeliveryLocationViewModel>();

        // Espace magasin
        services.AddTransient<StoreProductsPage>();
        services.AddTransient<StoreProductsViewModel>();
        services.AddTransient<StoreProductFormPage>();
        services.AddTransient<StoreProductFormViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Catalog.ProductPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Catalog.ProductViewModel>();
        services.AddTransient<StoreOfferPage>();
        services.AddTransient<StoreOfferViewModel>();

        // Espace magasin : accueil, commandes, détail ; son et vibration à chaque nouvelle commande
        services.AddSingleton<mobile.shippingVin.light.Services.Orders.NewOrderAlert>();
        services.AddSingleton<ISignOutCleanup>(sp => sp.GetRequiredService<mobile.shippingVin.light.Services.Orders.NewOrderAlert>());
        services.AddTransient<mobile.shippingVin.light.Pages.Driver.DriverMissionsPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Driver.DriverMissionsViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Driver.DriverCurrentPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Driver.DriverCurrentViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Driver.DriverHistoryPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Driver.DriverHistoryViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Driver.MissionPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Driver.MissionViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Driver.HandoverPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Driver.HandoverViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.StoreOrders.StoreHomePage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.StoreOrders.StoreHomeViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.StoreOrders.StoreOrdersPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.StoreOrders.StoreOrdersViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.StoreOrders.StoreOrderDetailPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.StoreOrders.StoreOrderDetailViewModel>();

        // Commande : panier (08), validation (08b), livraison et paiement (09), Mobile Money (10), suivi (11 / 11b)
        services.AddSingleton<mobile.shippingVin.light.Services.Orders.OrderUpdates>();
        services.AddSingleton<ISignOutCleanup>(sp => sp.GetRequiredService<mobile.shippingVin.light.Services.Orders.OrderUpdates>());
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.CartPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.CartViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.OrderWaitingPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.OrderWaitingViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.CheckoutPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.CheckoutViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.PaymentPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.PaymentViewModel>();
        services.AddSingleton<mobile.shippingVin.light.Services.Orders.ReorderService>();
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.MyOrdersPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.MyOrdersViewModel>();
        services.AddTransient<mobile.shippingVin.light.Pages.Orders.OrderTrackingPage>();
        services.AddTransient<mobile.shippingVin.light.ViewModels.Orders.OrderTrackingViewModel>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build().RegisterGlobalExceptionHandlers();
    }
}
