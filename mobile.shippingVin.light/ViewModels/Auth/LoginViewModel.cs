using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Configuration;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Navigation;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.ViewModels.Auth;

/// <summary>Écran 02 Connexion : téléphone ou e-mail + mot de passe ; l'espace ouvert dépend du rôle du compte.</summary>
public sealed partial class LoginViewModel(IAuthApi auth, AppNavigator navigator, IApiErrorPresenter errors)
    : ViewModelBase(errors), IQueryAttributable
{
    public const string InvalidCredentials = "Identifiant ou mot de passe incorrect.";

    [ObservableProperty] public partial string? Identifier { get; set; }
    [ObservableProperty] public partial string? Password { get; set; }
    [ObservableProperty] public partial string? IdentifierError { get; set; }
    [ObservableProperty] public partial string? PasswordError { get; set; }

    [ObservableProperty] public partial string Heading { get; set; } = "Bon retour parmi nous";
    [ObservableProperty] public partial string Subtitle { get; set; } = "Connectez-vous pour commander auprès des magasins de votre quartier.";

    /// <summary>« Créer un compte » (client) : masqué quand on vient des liens livreur / magasin.</summary>
    [ObservableProperty] public partial bool CanRegister { get; set; } = true;

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        var space = query.TryGetValue(Routes.LoginSpaceParameter, out var value) ? value as string : null;
        switch (space)
        {
            case LoginSpace.Driver:
                Heading = "Espace livreur";
                Subtitle = "Connectez-vous avec le compte livreur fourni par BOIT EXPRESS pour voir vos missions.";
                CanRegister = false;
                break;
            case LoginSpace.Store:
                Heading = "Espace magasin";
                Subtitle = "Connectez-vous avec le compte de votre magasin pour gérer vos produits et vos commandes.";
                CanRegister = false;
                break;
        }
    }

    [RelayCommand]
    private async Task SignInAsync()
    {
        var identifier = Identifier?.Trim() ?? "";
        IdentifierError = identifier.Length == 0 ? "Saisissez votre téléphone ou votre e-mail." : null;
        PasswordError = string.IsNullOrEmpty(Password) ? "Saisissez votre mot de passe." : null;
        if (IdentifierError is not null || PasswordError is not null)
        {
            return;
        }

        var response = await SubmitAsync(
            () => auth.LoginAsync(new LoginRequest(identifier, Password!)),
            ex =>
            {
                // Mauvais identifiants : message sous le formulaire, sans toast.
                if (ex is ApiException { StatusCode: HttpStatusCode.Unauthorized })
                {
                    ErrorMessage = ApiErrors.Title(ex) ?? InvalidCredentials;
                    return true;
                }

                var fields = ApiErrors.FieldErrors(ex);
                if (fields.Count == 0)
                {
                    return false;
                }

                IdentifierError = fields.GetValueOrDefault(nameof(LoginRequest.Identifier));
                PasswordError = fields.GetValueOrDefault(nameof(LoginRequest.Password));
                return true;
            });

        if (response is not null)
        {
            Password = null;
            await navigator.SignedInAsync(response);
        }
    }

    /// <summary>« Mot de passe oublié » — V1 : contact du support (pas de réinitialisation automatique).</summary>
    [RelayCommand]
    private static async Task ForgotPasswordAsync()
    {
        var write = await Shell.Current.DisplayAlertAsync(
            "Mot de passe oublié",
            $"Contactez le support BOIT EXPRESS ({SupportContact.Email}) en indiquant le téléphone ou l'e-mail de votre compte : "
                + "nous vous aiderons à retrouver l'accès.",
            "Écrire au support",
            "Fermer");
        if (write)
        {
            await SupportContact.WriteAsync("Mot de passe oublié");
        }
    }

    [RelayCommand]
    private static Task RegisterAsync() => Shell.Current.GoToAsync($"//{Routes.Welcome}/{Routes.Register}");
}
