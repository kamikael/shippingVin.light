using Microsoft.Extensions.Logging;
using CommunityToolkit.Maui;
using mobile.shippingVin.light.Pages;
using mobile.shippingVin.light.Pages.Store;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Api;
using mobile.shippingVin.light.Services.Photos;
using mobile.shippingVin.light.ViewModels;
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

        // Services
        services.AddSingleton<IConnectivityService, ConnectivityService>();
        services.AddSingleton<IApiErrorPresenter, ApiErrorPresenter>();
        services.AddBoitExpressApi();
        services.AddSingleton<IPhotoPicker, PhotoPicker>();
        services.AddSingleton<IPhotoUploader, PhotoUploader>();

        // Navigation, pages et ViewModels (une page par écran : transitoires)
        services.AddSingleton<AppShell>();
        services.AddSingleton<ConnectivityBannerViewModel>();
        services.AddTransient<WelcomePage>();
        services.AddTransient<WelcomeViewModel>();

        // Espace magasin
        services.AddTransient<StoreProductsPage>();
        services.AddTransient<StoreProductsViewModel>();
        services.AddTransient<StoreProductFormPage>();
        services.AddTransient<StoreProductFormViewModel>();

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
