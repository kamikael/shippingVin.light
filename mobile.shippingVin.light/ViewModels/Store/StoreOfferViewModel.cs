using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Offers;

namespace mobile.shippingVin.light.ViewModels.Store;

/// <summary>Durée proposée en un appui (« 7 jours »), comme sur les outils promo des plateformes de livraison.</summary>
public sealed partial class DurationChoice(int days) : ObservableObject
{
    public int Days { get; } = days;
    public string Label { get; } = $"{days} jours";

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>
/// « Mon offre de la semaine » (espace magasin) : accroche, précision facultative, fin de l'offre (au plus 14 jours),
/// avec l'aperçu de la carte telle que les clients de la ville la verront en haut de leur accueil.
/// Une offre par magasin : enregistrer remplace l'actuelle ; « Retirer l'offre » la masque tout de suite.
/// </summary>
public sealed partial class StoreOfferViewModel(IStoreOfferApi offers, IApiErrorPresenter errors) : ViewModelBase(errors)
{
    private DateOnly _today = DateOnly.FromDateTime(DateTime.Today);
    private bool _loaded;

    public IReadOnlyList<DurationChoice> Durations { get; } = [new(3), new(7), new(StoreOfferRules.MaxDays)];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewTitle))]
    public partial string? OfferTitle { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewDetails), nameof(HasPreviewDetails))]
    public partial string? Details { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PreviewFooter))]
    public partial DateTime? EndsOn { get; set; }

    [ObservableProperty] public partial DateTime MinimumDate { get; set; } = DateTime.Today;
    [ObservableProperty] public partial DateTime MaximumDate { get; set; } = DateTime.Today.AddDays(StoreOfferRules.MaxDays - 1);

    /// <summary>Une offre est enregistrée (en cours ou terminée) : bouton « Retirer l'offre ».</summary>
    [ObservableProperty] public partial bool HasOffer { get; set; }

    /// <summary>« En ligne jusqu'au 31 décembre » / « Terminée : créez-en une nouvelle » / explication.</summary>
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    [ObservableProperty] public partial bool IsRunning { get; set; }

    [ObservableProperty] public partial string? TitleError { get; set; }
    [ObservableProperty] public partial string? DetailsError { get; set; }
    [ObservableProperty] public partial string? EndsOnError { get; set; }

    public int TitleMaxLength => StoreOfferRules.TitleMaxLength;
    public int DetailsMaxLength => StoreOfferRules.DetailsMaxLength;

    // ---------- Aperçu (carte du carrousel client) ----------
    public string PreviewTitle => string.IsNullOrWhiteSpace(OfferTitle) ? "-15 % sur les champagnes" : OfferTitle.Trim();
    public string? PreviewDetails => string.IsNullOrWhiteSpace(Details) ? null : Details.Trim();
    public bool HasPreviewDetails => PreviewDetails is not null;

    public string PreviewFooter => EndsOn is { } end
        ? StoreOfferRules.EndsText(DateOnly.FromDateTime(end), _today)
        : "Choisissez la fin de l'offre";

    /// <summary>Une seule fois : revenir du sélecteur de date ne doit pas effacer la saisie.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        if (_loaded)
        {
            return;
        }

        var mine = await RunAsync(() => offers.GetMyOfferAsync());
        if (mine is not null)
        {
            _loaded = true;
            Show(mine, fillForm: true);
        }
    }

    [RelayCommand]
    private void SelectDuration(DurationChoice choice) => EndsOn = _today.AddDays(choice.Days - 1).ToDateTime(TimeOnly.MinValue);

    partial void OnEndsOnChanged(DateTime? value)
    {
        EndsOnError = null;
        foreach (var d in Durations)
        {
            d.IsSelected = value is { } end && DateOnly.FromDateTime(end) == _today.AddDays(d.Days - 1);
        }
    }

    partial void OnOfferTitleChanged(string? value) => TitleError = null;

    partial void OnDetailsChanged(string? value) => DetailsError = null;

    [RelayCommand]
    private async Task SaveAsync()
    {
        TitleError = string.IsNullOrWhiteSpace(OfferTitle) ? "Indiquez l'offre (ex. « -15 % sur les champagnes »)." : null;
        EndsOnError = EndsOn is null ? "Choisissez jusqu'à quand l'offre est valable." : null;
        if (TitleError is not null || EndsOnError is not null)
        {
            return;
        }

        var request = new SaveStoreOfferRequest(
            OfferTitle!.Trim(),
            string.IsNullOrWhiteSpace(Details) ? null : Details.Trim(),
            DateOnly.FromDateTime(EndsOn!.Value));
        var saved = await SubmitAsync(() => offers.SaveMyOfferAsync(request), ShowServerErrors);
        if (saved is null)
        {
            return;
        }

        Show(saved, fillForm: false);
        await Toast.Make("Offre en ligne : les clients de votre ville la voient sur leur accueil.").Show();
    }

    [RelayCommand]
    private async Task RemoveAsync()
    {
        if (!await Shell.Current.DisplayAlertAsync(
                "Retirer l'offre", "L'offre disparaît tout de suite de l'accueil des clients.", "Retirer", "Annuler"))
        {
            return;
        }

        var cleared = await RunAsync(() => offers.DeleteMyOfferAsync());
        if (cleared is null)
        {
            return;
        }

        Show(cleared, fillForm: true);
        await Toast.Make("Offre retirée.").Show();
    }

    private void Show(MyStoreOfferResponse mine, bool fillForm)
    {
        _today = mine.Today;
        MinimumDate = mine.Today.ToDateTime(TimeOnly.MinValue);
        MaximumDate = mine.MaxEndsOn.ToDateTime(TimeOnly.MinValue);
        HasOffer = mine.HasOffer;
        IsRunning = mine.IsRunning;
        StatusText = Status(mine);

        if (fillForm)
        {
            OfferTitle = mine.Title;
            Details = mine.Details;
            // Offre terminée : on garde le texte pour la relancer, mais il faut une nouvelle date de fin.
            EndsOn = mine.IsRunning ? mine.EndsOn?.ToDateTime(TimeOnly.MinValue) : null;
        }

        OnPropertyChanged(nameof(PreviewFooter));
    }

    private static string Status(MyStoreOfferResponse mine) => mine switch
    {
        { HasOffer: false } =>
            "Aucune offre en ce moment. Une offre apparaît en haut de l'accueil des clients de votre ville jusqu'à sa date de fin.",
        { IsRunning: true, EndsOn: { } end } => $"En ligne · {StoreOfferRules.EndsText(end, mine.Today)}",
        _ => "Offre terminée : elle n'est plus visible. Choisissez une nouvelle date pour la relancer.",
    };

    private bool ShowServerErrors(Exception ex)
    {
        if (ApiErrors.Code(ex) is "offer_end_in_past" or "offer_too_long")
        {
            EndsOnError = ApiErrors.Title(ex);
            return true;
        }

        var fields = ApiErrors.FieldErrors(ex);
        if (fields.Count == 0)
        {
            return false;
        }

        TitleError = fields.GetValueOrDefault(nameof(SaveStoreOfferRequest.Title));
        DetailsError = fields.GetValueOrDefault(nameof(SaveStoreOfferRequest.Details));
        EndsOnError = fields.GetValueOrDefault(nameof(SaveStoreOfferRequest.EndsOn));
        return true;
    }
}
