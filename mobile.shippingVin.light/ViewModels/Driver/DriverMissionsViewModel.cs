using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Driver;
using mobile.shippingVin.light.Services.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>
/// « Missions disponibles » : « Livreur · Douala », « Bonjour Paul », interrupteur de disponibilité, tuiles du jour et
/// missions proposées (Détails, Accepter la mission), mises à jour en direct : une mission prise disparaît aussitôt.
/// </summary>
public sealed partial class DriverMissionsViewModel(IDriverSpaceApi driverSpace, OrderUpdates updates, MissionOutbox outbox, IApiErrorPresenter errors)
    : DriverLiveViewModel(driverSpace, updates, outbox, errors)
{
    private bool _applyingSwitch;

    public ObservableCollection<MissionCard> Offered { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string CityLine { get; set; } = "Livreur";
    [ObservableProperty] public partial string Hello { get; set; } = "Bonjour";
    [ObservableProperty] public partial bool IsAvailable { get; set; }
    [ObservableProperty] public partial string AvailabilityLabel { get; set; } = "";
    [ObservableProperty] public partial bool IsActive { get; set; }

    /// <summary>Compte pas encore validé, refusé ou suspendu : pas de missions.</summary>
    [ObservableProperty] public partial string? AccountMessage { get; set; }

    [ObservableProperty] public partial string DeliveredToday { get; set; } = "0";
    [ObservableProperty] public partial string CashToRemit { get; set; } = "0 F";
    [ObservableProperty] public partial string OfferedTitle { get; set; } = "";
    [ObservableProperty] public partial string? EmptyText { get; set; }

    /// <summary>« 1 remise en attente du réseau… » : actions gardées hors réseau, renvoyées automatiquement.</summary>
    [ObservableProperty] public partial string? PendingText { get; set; }

    protected override async Task LoadAsync(bool quiet)
    {
        var pending = await Outbox.PendingReferencesAsync();
        PendingText = pending.Count switch
        {
            0 => null,
            1 => $"{pending[0]} : remise ou échec en attente du réseau, envoi automatique dès son retour.",
            var n => $"{n} remises ou échecs en attente du réseau, envoi automatique dès son retour.",
        };

        var profile = quiet ? await QuietAsync(() => DriverSpace.GetMeAsync()) : await RunAsync(() => DriverSpace.GetMeAsync());
        if (profile is null)
        {
            return;
        }

        var summary = await QuietAsync(() => DriverSpace.GetSummaryAsync());
        var missions = await QuietAsync(() => DriverSpace.GetMissionsAsync());

        CityLine = $"Livreur · {profile.CityName}";
        Hello = $"Bonjour {profile.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()}";
        IsActive = profile.Status == DriverStatus.Active;
        AccountMessage = profile.Status switch
        {
            DriverStatus.Pending => "Votre compte est en cours de validation : vous recevrez des missions dès qu'il sera validé.",
            DriverStatus.Rejected => $"Votre compte a été refusé{(profile.RejectionReason is { } r ? $" : {r}" : ".")}",
            DriverStatus.Suspended => "Votre compte est suspendu : contactez BOIT EXPRESS.",
            _ => null,
        };
        SetSwitch(summary?.IsAvailable ?? profile.IsAvailable);
        if (summary is not null)
        {
            DeliveredToday = summary.DeliveredToday.ToString();
            CashToRemit = Formats.Fcfa(summary.CashToRemit);
        }

        if (missions is not null)
        {
            Offered.Clear();
            foreach (var mission in missions.Offered)
            {
                Offered.Add(new MissionCard(mission));
            }
        }

        UpdateTitle();
        IsLoaded = true;
    }

    /// <summary>Mission prise par un autre livreur : retirée tout de suite.</summary>
    protected override Task OnWithdrawnAsync(string reference)
    {
        if (Offered.FirstOrDefault(m => m.Reference == reference) is { } card)
        {
            Offered.Remove(card);
            UpdateTitle();
        }

        return LoadAsync(quiet: true);
    }

    /// <summary>Interrupteur : seuls les livreurs disponibles reçoivent des missions.</summary>
    async partial void OnIsAvailableChanged(bool value)
    {
        UpdateAvailabilityLabel();
        if (_applyingSwitch)
        {
            return;
        }

        var summary = await RunAsync(() => DriverSpace.SetAvailabilityAsync(new SetDriverAvailabilityRequest(value)));
        if (summary is null)
        {
            SetSwitch(!value); // échec : on remet l'interrupteur comme avant
            return;
        }

        await LoadAsync(quiet: true);
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync(quiet: false);

    [RelayCommand]
    private Task DetailsAsync(MissionCard card) => MissionViewModel.OpenAsync(card.Reference);

    /// <summary>« Accepter la mission » : premier arrivé gagne ; sinon le message « déjà prise » s'affiche et la carte part.</summary>
    [RelayCommand]
    private async Task AcceptAsync(MissionCard card)
    {
        var accepted = await RunAsync(() => DriverSpace.AcceptMissionAsync(card.Reference));
        if (accepted is null)
        {
            await LoadAsync(quiet: true);
            return;
        }

        await Toast.Make($"Mission {card.Reference} acceptée : direction le magasin.").Show();
        await MissionViewModel.OpenAsync(card.Reference);
    }

    private void SetSwitch(bool value)
    {
        _applyingSwitch = true;
        IsAvailable = value;
        _applyingSwitch = false;
        UpdateAvailabilityLabel();
    }

    private void UpdateAvailabilityLabel() => AvailabilityLabel = IsAvailable ? "Disponible" : "Indisponible";

    private void UpdateTitle()
    {
        OfferedTitle = Offered.Count switch
        {
            0 => "Aucune mission disponible",
            1 => "1 mission disponible",
            var n => $"{n} missions disponibles",
        };
        EmptyText = Offered.Count > 0 ? null
            : !IsActive ? null
            : IsAvailable ? "Les nouvelles missions de votre ville arrivent ici en direct."
            : "Passez « Disponible » pour recevoir les missions de votre ville.";
    }
}
