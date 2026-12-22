using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Offers;
using shared.shippingVin.light.Enums;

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
/// « Offre de la semaine » (espace magasin) : accroche, précision facultative, fin de l'offre (au plus 14 jours),
/// avec l'aperçu de la carte telle que les clients de la ville la verront en haut de leur accueil.
/// Le magasin envoie une demande ; BOIT EXPRESS la valide (elle s'affiche) ou la refuse avec un motif.
/// Une offre par magasin : renvoyer remplace l'actuelle et repart en validation ; « Retirer l'offre » la supprime.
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

    /// <summary>Une offre est enregistrée (en attente, en ligne, refusée ou terminée) : bouton « Retirer l'offre ».</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaveText))]
    public partial bool HasOffer { get; set; }

    /// <summary>« En attente de validation », « En ligne · Jusqu'au 31 décembre », « Refusée : motif »…</summary>
    [ObservableProperty] public partial string StatusText { get; set; } = "";

    [ObservableProperty] public partial bool IsRunning { get; set; }

    [ObservableProperty] public partial bool IsRejected { get; set; }

    /// <summary>Une offre en ligne qu'on modifie repasse en validation : on prévient avant l'envoi.</summary>
    public string SaveText => HasOffer ? "Envoyer la nouvelle demande" : "Envoyer la demande";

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

        if (IsRunning && !await Shell.Current.DisplayAlertAsync(
                "Modifier l'offre en ligne ?",
                "Votre offre actuelle sera masquée le temps que BOIT EXPRESS valide la nouvelle version.",
                "Envoyer", "Annuler"))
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
        await Toast.Make("Demande envoyée : votre offre s'affichera dès que BOIT EXPRESS l'aura validée.").Show();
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
        IsRejected = mine.Status == OfferStatus.Rejected;
        StatusText = Status(mine);

        if (fillForm)
        {
            OfferTitle = mine.Title;
            Details = mine.Details;
            // Offre terminée : on garde le texte pour la relancer, mais il faut une nouvelle date de fin.
            EndsOn = mine.IsExpired ? null : mine.EndsOn?.ToDateTime(TimeOnly.MinValue);
        }

        OnPropertyChanged(nameof(PreviewFooter));
    }

    private static string Status(MyStoreOfferResponse mine) => mine switch
    {
        { HasOffer: false } =>
            "Aucune offre en ce moment. Envoyez une demande : une fois validée par BOIT EXPRESS, elle apparaît en haut de "
            + "l'accueil des clients de votre ville jusqu'à sa date de fin.",
        { IsExpired: true } => "Offre terminée : elle n'est plus visible. Choisissez une nouvelle date et renvoyez-la.",
        { IsRunning: true, EndsOn: { } end } => $"Validée et en ligne · {StoreOfferRules.EndsText(end, mine.Today)}",
        { Status: OfferStatus.Pending } => "Demande envoyée : en attente de validation par BOIT EXPRESS.",
        { Status: OfferStatus.Rejected } =>
            $"Offre refusée par BOIT EXPRESS. Motif : {mine.RejectionReason ?? "non précisé"}. Corrigez-la puis renvoyez la demande.",
        _ => "",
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
