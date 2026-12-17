using System.Net;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Navigation;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.ViewModels.Auth;

/// <summary>
/// Écran 03 Inscription client. Contrôles locaux identiques à ceux de l'API (retour immédiat) ;
/// l'âge minimum (paramètre du back office) est vérifié par l'API et son refus s'affiche sous la date de naissance.
/// </summary>
public sealed partial class RegisterViewModel(IAuthApi auth, AppNavigator navigator, TimeProvider time, IApiErrorPresenter errors)
    : ViewModelBase(errors)
{
    [ObservableProperty] public partial string? FullName { get; set; }
    [ObservableProperty] public partial string? PhoneNumber { get; set; }
    [ObservableProperty] public partial string? Email { get; set; }
    [ObservableProperty] public partial string? BirthDay { get; set; }
    [ObservableProperty] public partial string? BirthMonth { get; set; }
    [ObservableProperty] public partial string? BirthYear { get; set; }
    [ObservableProperty] public partial string? Password { get; set; }
    [ObservableProperty] public partial bool AcceptTerms { get; set; }

    [ObservableProperty] public partial string? FullNameError { get; set; }
    [ObservableProperty] public partial string? PhoneNumberError { get; set; }
    [ObservableProperty] public partial string? EmailError { get; set; }
    [ObservableProperty] public partial string? DateOfBirthError { get; set; }
    [ObservableProperty] public partial string? PasswordError { get; set; }
    [ObservableProperty] public partial string? AcceptTermsError { get; set; }

    partial void OnAcceptTermsChanged(bool value)
    {
        if (value)
        {
            AcceptTermsError = null;
        }
    }

    [RelayCommand]
    private async Task RegisterAsync()
    {
        if (!Validate(out var request))
        {
            return;
        }

        var response = await SubmitAsync(() => auth.RegisterAsync(request), ShowServerErrors);
        if (response is not null)
        {
            Password = null;
            await navigator.SignedInAsync(response); // client sans ville → écran 04
        }
    }

    private bool Validate(out RegisterRequest request)
    {
        var fullName = FullName?.Trim() ?? "";
        var phone = PhoneNumber?.Trim() ?? "";
        var email = Email?.Trim() ?? "";
        var password = Password ?? "";

        FullNameError = fullName.Length == 0 ? "Le nom complet est obligatoire."
            : fullName.Length < 2 ? "Le nom complet est trop court."
            : fullName.Length > 150 ? "Le nom complet ne doit pas dépasser 150 caractères."
            : null;

        PhoneNumberError = phone.Length == 0 ? "Le téléphone est obligatoire." : null;

        EmailError = email.Length == 0 ? "L'e-mail est obligatoire."
            : !EmailPattern().IsMatch(email) ? "Adresse e-mail invalide."
            : null;

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        DateOfBirthError = !BirthDate.TryParse(BirthDay, BirthMonth, BirthYear, out var dateOfBirth) || dateOfBirth >= today
            ? BirthDate.Invalid
            : null;

        PasswordError = password.Length == 0 ? "Le mot de passe est obligatoire."
            : password.Length < 8 ? "Le mot de passe doit contenir au moins 8 caractères."
            : !password.Any(char.IsAsciiLetter) ? "Le mot de passe doit contenir au moins une lettre."
            : !password.Any(char.IsAsciiDigit) ? "Le mot de passe doit contenir au moins un chiffre."
            : null;

        AcceptTermsError = AcceptTerms ? null : "Vous devez certifier être majeur(e) et accepter les conditions d'utilisation.";

        request = new RegisterRequest(fullName, phone, email, dateOfBirth, password, AcceptTerms);
        return FullNameError is null && PhoneNumberError is null && EmailError is null
            && DateOfBirthError is null && PasswordError is null && AcceptTermsError is null;
    }

    /// <summary>Erreurs de l'API sous les champs concernés (dont le refus pour âge insuffisant).</summary>
    private bool ShowServerErrors(Exception ex)
    {
        if (ex is ApiException { StatusCode: HttpStatusCode.Conflict })
        {
            var message = ApiErrors.Title(ex);
            switch (ApiErrors.Code(ex))
            {
                case "phone_taken":
                    PhoneNumberError = message;
                    return true;
                case "email_taken":
                    EmailError = message;
                    return true;
                default:
                    return false;
            }
        }

        var fields = ApiErrors.FieldErrors(ex);
        if (fields.Count == 0)
        {
            return false;
        }

        FullNameError = fields.GetValueOrDefault(nameof(RegisterRequest.FullName));
        PhoneNumberError = fields.GetValueOrDefault(nameof(RegisterRequest.PhoneNumber));
        EmailError = fields.GetValueOrDefault(nameof(RegisterRequest.Email));
        DateOfBirthError = fields.GetValueOrDefault(nameof(RegisterRequest.DateOfBirth));
        PasswordError = fields.GetValueOrDefault(nameof(RegisterRequest.Password));
        AcceptTermsError = fields.GetValueOrDefault(nameof(RegisterRequest.AcceptTerms));

        // Champ inconnu de l'écran : message général en plus.
        var known = new[] { FullNameError, PhoneNumberError, EmailError, DateOfBirthError, PasswordError, AcceptTermsError };
        if (known.All(e => e is null))
        {
            ErrorMessage = string.Join(" ", fields.Values);
        }

        return true;
    }

    [RelayCommand]
    private static Task LoginAsync() => Shell.Current.GoToAsync($"//{Routes.Welcome}/{Routes.Login}");

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();
}
