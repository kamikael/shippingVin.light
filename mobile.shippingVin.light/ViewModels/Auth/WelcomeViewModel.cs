using CommunityToolkit.Mvvm.Input;

namespace mobile.shippingVin.light.ViewModels.Auth;

/// <summary>Écran 01 Bienvenue : commander (inscription client), se connecter, accès livreur / magasin.</summary>
public sealed partial class WelcomeViewModel
{
    [RelayCommand]
    private static Task OrderAsync() => Shell.Current.GoToAsync(Routes.Register);

    [RelayCommand]
    private static Task LoginAsync() => Shell.Current.GoToAsync(Routes.Login);

    [RelayCommand]
    private static Task DriverAsync() => Shell.Current.GoToAsync($"{Routes.Login}?{Routes.LoginSpaceParameter}={LoginSpace.Driver}");

    [RelayCommand]
    private static Task StoreAsync() => Shell.Current.GoToAsync($"{Routes.Login}?{Routes.LoginSpaceParameter}={LoginSpace.Store}");
}

/// <summary>Espace annoncé par le lien suivi sur l'accueil (le vrai espace dépend du rôle du compte).</summary>
public static class LoginSpace
{
    public const string Driver = "driver";
    public const string Store = "store";
}
