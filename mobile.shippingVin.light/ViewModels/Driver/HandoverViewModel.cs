using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>« Pièce présentée » (bouton radio).</summary>
public sealed partial class DocumentChoice(IdDocumentType value) : ObservableObject
{
    public IdDocumentType Value { get; } = value;
    public string Label { get; } = DeliveryOutcomeLabels.Of(value);

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>« Impossible de livrer ? » : motif d'échec (bouton radio).</summary>
public sealed partial class FailureChoice(DeliveryFailureReason value, string label) : ObservableObject
{
    public DeliveryFailureReason Value { get; } = value;
    public string Label { get; } = label;

    [ObservableProperty] public partial bool IsSelected { get; set; }
}

/// <summary>
/// « Remise au client » (étape 3 sur 3) : contrôle d'âge obligatoire (pièce présentée + « le client est majeur ») avant
/// « Confirmer la remise » ; paiement à la livraison : espèces encaissées. Sinon « Signaler un échec de livraison ».
/// </summary>
public sealed partial class HandoverViewModel(IDriverSpaceApi driverSpace, IApiErrorPresenter errors) : ViewModelBase(errors), IQueryAttributable
{
    public const string ReferenceParameter = "reference";

    private string _reference = "";
    private decimal _cashToCollect;

    public ObservableCollection<DocumentChoice> Documents { get; } =
        [new(IdDocumentType.NationalIdCard), new(IdDocumentType.Passport), new(IdDocumentType.DrivingLicence)];

    /// <summary>Motifs de la maquette (« Pièce refusée ou client mineur » : âge non prouvé, signalement sur le client).</summary>
    public ObservableCollection<FailureChoice> Failures { get; } =
    [
        new(DeliveryFailureReason.CustomerAbsent, "Client absent ou injoignable"),
        new(DeliveryFailureReason.AgeNotProven, "Pièce refusée ou client mineur"),
        new(DeliveryFailureReason.AddressNotFound, "Adresse introuvable"),
    ];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string Subtitle { get; set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmText))]
    public partial bool AgeChecked { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmText))]
    public partial IdDocumentType? Document { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmText))]
    public partial bool IsCash { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanConfirm), nameof(ConfirmText))]
    public partial bool CashCollected { get; set; }

    [ObservableProperty] public partial string CashText { get; set; } = "";
    [ObservableProperty] public partial string? FailureError { get; set; }

    public bool CanConfirm => AgeChecked && Document is not null && (!IsCash || CashCollected);

    /// <summary>Bouton grisé tant que le contrôle d'âge n'est pas fait (maquette).</summary>
    public string ConfirmText => CanConfirm ? "Confirmer la remise"
        : Document is null ? "Choisissez la pièce présentée"
        : !AgeChecked ? "Cochez le contrôle d'âge pour confirmer"
        : "Cochez les espèces encaissées pour confirmer";

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(ReferenceParameter, out var value) && value?.ToString() is { Length: > 0 } reference)
        {
            _reference = Uri.UnescapeDataString(reference);
        }
    }

    public async Task LoadAsync()
    {
        var detail = await RunAsync(() => driverSpace.GetMissionAsync(_reference));
        if (detail is null)
        {
            return;
        }

        Subtitle = $"Étape 3 sur 3 · {detail.Mission.Reference}{(detail.ClientName is { } name ? $" · {name}" : "")}";
        _cashToCollect = detail.Mission.CashToCollect;
        IsCash = _cashToCollect > 0;
        CashText = $"J'ai encaissé {Formats.Fcfa(_cashToCollect)} en espèces.";
        IsLoaded = true;
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync();

    [RelayCommand]
    private void SelectDocument(DocumentChoice choice)
    {
        foreach (var d in Documents)
        {
            d.IsSelected = d == choice;
        }

        Document = choice.Value;
    }

    [RelayCommand]
    private void SelectFailure(FailureChoice choice)
    {
        foreach (var f in Failures)
        {
            f.IsSelected = f == choice;
        }

        FailureError = null;
    }

    [RelayCommand]
    private void ToggleAge() => AgeChecked = !AgeChecked;

    [RelayCommand]
    private void ToggleCash() => CashCollected = !CashCollected;

    /// <summary>« Confirmer la remise » : livrée ; espèces ajoutées à « à reverser ».</summary>
    [RelayCommand]
    private async Task ConfirmAsync()
    {
        if (!CanConfirm || Document is not { } document)
        {
            return;
        }

        var request = new DeliverMissionRequest(true, document, IsCash, IsCash ? _cashToCollect : null);
        if (await RunAsync(() => driverSpace.DeliverAsync(_reference, request)) is null)
        {
            return;
        }

        await Toast.Make(IsCash
            ? $"Commande {_reference} remise : {Formats.Fcfa(_cashToCollect)} ajoutés à vos espèces à reverser."
            : $"Commande {_reference} remise. Merci !").Show();
        await Shell.Current.GoToAsync("//driver-missions");
    }

    /// <summary>« Signaler un échec de livraison » : commande échouée, colis rapporté au magasin.</summary>
    [RelayCommand]
    private async Task FailAsync()
    {
        if (Failures.FirstOrDefault(f => f.IsSelected) is not { } failure)
        {
            FailureError = "Choisissez ce qui empêche la livraison.";
            return;
        }

        var confirmed = await Shell.Current.DisplayAlertAsync("Signaler un échec",
            $"« {failure.Label} » : la commande ne sera pas livrée et vous rapportez le colis au magasin.", "Signaler", "Annuler");
        if (!confirmed || await RunAsync(() => driverSpace.FailAsync(_reference, new FailMissionRequest(failure.Value))) is null)
        {
            return;
        }

        await Toast.Make($"Échec signalé pour {_reference} : rapportez le colis au magasin.").Show();
        await Shell.Current.GoToAsync("//driver-missions");
    }
}
