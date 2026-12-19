using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Services.Navigation;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Auth;

namespace mobile.shippingVin.light.ViewModels.Auth;

/// <summary>
/// Écran 04 Choix de la ville : villes actives uniquement, ni quartier ni géolocalisation.
/// Après l'inscription (« Continuer » → espace client) ou depuis le Profil (« Enregistrer » → retour).
/// </summary>
public sealed partial class CityViewModel(
    IReferenceDataApi referenceData,
    IAuthApi auth,
    AuthSession session,
    AppNavigator navigator,
    IApiErrorPresenter errors) : ViewModelBase(errors), IQueryAttributable
{
    public const string ChangeModeParameter = "mode";
    public const string ChangeMode = "change";

    public ObservableCollection<CityChoice> Cities { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SubmitText))]
    public partial bool IsChange { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    public partial bool IsLoaded { get; set; }

    public string SubmitText => IsChange ? "Enregistrer" : "Continuer";

    public bool IsEmpty => IsLoaded && Cities.Count == 0;

    public void ApplyQueryAttributes(IDictionary<string, object> query) =>
        IsChange = query.TryGetValue(ChangeModeParameter, out var mode) && mode as string == ChangeMode;

    [RelayCommand]
    private async Task LoadAsync()
    {
        var cities = await RunAsync(() => referenceData.GetCitiesAsync());
        if (cities is null)
        {
            return;
        }

        var current = (await session.GetUserAsync())?.CityId;
        Cities.Clear();
        foreach (var city in cities.OrderBy(c => c.Name, StringComparer.CurrentCulture))
        {
            Cities.Add(new CityChoice(city.Id, city.Name) { IsSelected = city.Id == current });
        }

        IsLoaded = true;
        OnPropertyChanged(nameof(IsEmpty));
    }

    [RelayCommand]
    private void Select(CityChoice choice)
    {
        foreach (var city in Cities)
        {
            city.IsSelected = city == choice;
        }

        ErrorMessage = null;
    }

    [RelayCommand]
    private async Task SubmitAsync()
    {
        if (Cities.FirstOrDefault(c => c.IsSelected) is not { } selected)
        {
            ErrorMessage = "Choisissez votre ville.";
            return;
        }

        var profile = await RunAsync(() => auth.SetCityAsync(new SetCityRequest(selected.Id)));
        if (profile is null)
        {
            return;
        }

        await session.UpdateUserAsync(profile);
        if (IsChange)
        {
            await Shell.Current.GoToAsync("..");
            await Toast.Make($"Ville enregistrée : {profile.CityName}").Show();
        }
        else
        {
            await navigator.CityChosenAsync();
        }
    }

    /// <summary>
    /// Flèche retour. Depuis le Profil : page précédente. Après l'inscription, il n'y a pas de page précédente
    /// (le compte existe) : retour à l'accueil, déconnecté ; la ville sera redemandée à la prochaine connexion.
    /// </summary>
    [RelayCommand]
    private async Task BackAsync()
    {
        if (IsChange)
        {
            await Shell.Current.GoToAsync("..");
            return;
        }

        var leave = await Shell.Current.DisplayAlertAsync(
            "Revenir à l'accueil ?",
            "Votre compte est créé. Vous choisirez votre ville à votre prochaine connexion.",
            "Revenir à l'accueil",
            "Rester");
        if (leave)
        {
            await navigator.SignOutAsync();
        }
    }

    /// <summary>Inscription : sortir sans choisir (autre compte).</summary>
    [RelayCommand]
    private Task SignOutAsync() => navigator.SignOutAsync();
}

public sealed partial class CityChoice(Guid id, string name) : ObservableObject
{
    public Guid Id { get; } = id;
    public string Name { get; } = name;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}
