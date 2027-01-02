using System.Collections.ObjectModel;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Driver;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>« 1 × Domaine des Collines 2019 » · « 75 cl ».</summary>
public sealed record MissionLineItem(string Title, string Volume);

/// <summary>
/// « Mission BX-1042 » : proposée (Accepter la mission), étape 1 « Récupérer au magasin » (J'ai récupéré la commande),
/// étape 2 « Livrer au client » (Je suis chez le client → écran Remise, étape 3). « Naviguer » ouvre Google Maps sur la
/// position exacte ; « Appeler » ouvre le téléphone.
/// </summary>
public sealed partial class MissionViewModel(
    IDriverSpaceApi driverSpace,
    OrderUpdates updates,
    MissionOutbox outbox,
    ILogger<MissionViewModel> logger,
    IApiErrorPresenter errors) : DriverLiveViewModel(driverSpace, updates, outbox, errors), IQueryAttributable
{
    public const string ReferenceParameter = "reference";

    private string _reference = "";
    private MissionDetailResponse? _detail;
    private bool _outcomePending;

    public static Task OpenAsync(string reference) =>
        Shell.Current.GoToAsync($"{Routes.Mission}?{ReferenceParameter}={Uri.EscapeDataString(reference)}");

    public ObservableCollection<MissionLineItem> Lines { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";
    [ObservableProperty] public partial string Subtitle { get; set; } = "";
    [ObservableProperty] public partial int Step { get; set; }
    [ObservableProperty] public partial bool IsStoreStep { get; set; }
    [ObservableProperty] public partial bool IsClientStep { get; set; }

    /// <summary>Barres d'étapes 1, 2, 3 remplies.</summary>
    [ObservableProperty] public partial bool ReachedStore { get; set; }
    [ObservableProperty] public partial bool ReachedClient { get; set; }
    [ObservableProperty] public partial bool ReachedHandover { get; set; }

    [ObservableProperty] public partial string StoreName { get; set; } = "";
    [ObservableProperty] public partial string StoreLine { get; set; } = "";

    [ObservableProperty] public partial string ClientName { get; set; } = "";
    [ObservableProperty] public partial string ClientAddress { get; set; } = "";
    [ObservableProperty] public partial bool CanNavigateClient { get; set; }
    [ObservableProperty] public partial bool CanCallClient { get; set; }

    /// <summary>« Position non fournie, appelez le client » ou, avant d'accepter, pourquoi le contact est masqué.</summary>
    [ObservableProperty] public partial string? ClientHint { get; set; }

    [ObservableProperty] public partial string PaymentLine { get; set; } = "";
    [ObservableProperty] public partial bool IsSettled { get; set; }
    [ObservableProperty] public partial string? MainAction { get; set; }

    /// <summary>« Je ne peux plus faire cette mission » : acceptée mais pas encore récupérée.</summary>
    [ObservableProperty] public partial bool CanAbandon { get; set; }

    /// <summary>Motifs proposés au livreur qui abandonne.</summary>
    internal static readonly (MissionAbandonReason Reason, string Label)[] AbandonReasons =
    [
        (MissionAbandonReason.VehicleBreakdown, "Panne du véhicule"),
        (MissionAbandonReason.Accident, "Accident"),
        (MissionAbandonReason.Other, "Autre empêchement"),
    ];

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue(ReferenceParameter, out var value) && value?.ToString() is { Length: > 0 } reference)
        {
            _reference = Uri.UnescapeDataString(reference);
        }
    }

    protected override async Task LoadAsync(bool quiet)
    {
        _outcomePending = (await Outbox.PendingReferencesAsync()).Contains(_reference);
        var detail = quiet
            ? await QuietAsync(() => DriverSpace.GetMissionAsync(_reference))
            : await RunAsync(() => DriverSpace.GetMissionAsync(_reference));
        if (detail is not null)
        {
            Show(detail);
        }
    }

    /// <summary>Changement d'état de cette commande (payée, prête, annulée…) : relecture.</summary>
    protected override Task OnOrderChangedAsync(string reference) => reference == _reference ? LoadAsync(quiet: true) : Task.CompletedTask;

    /// <summary>Mission proposée prise par un autre livreur pendant que celui-ci la regarde : retour à la liste.</summary>
    protected override async Task OnWithdrawnAsync(string reference)
    {
        if (reference == _reference && Step == 0)
        {
            await Toast.Make("Un autre livreur a déjà pris cette mission.").Show();
            await Shell.Current.GoToAsync("..");
        }
    }

    private void Show(MissionDetailResponse detail)
    {
        _detail = detail;
        var m = detail.Mission;
        Step = DriverTexts.Step(m);
        IsStoreStep = Step == 1;
        IsClientStep = Step == 2;
        ReachedStore = Step >= 1;
        ReachedClient = Step >= 2;
        ReachedHandover = Step >= 3;
        Title = $"Mission {m.Reference}";
        Subtitle = Step switch
        {
            0 => $"Mission proposée · gain {Store.Formats.Fcfa(m.DriverEarning)}",
            1 => "Étape 1 sur 3 · Récupérer la commande",
            2 when _outcomePending => "Remise ou échec en attente du réseau",
            2 => "Étape 2 sur 3 · Livrer au client",
            _ => $"Terminée · {DriverTexts.Outcome(m)}",
        };

        StoreName = m.StoreName;
        StoreLine = DriverTexts.Ready(m) is { } ready ? $"{detail.StoreAddress} · {ready}" : detail.StoreAddress;

        var accepted = Step > 0;
        ClientName = detail.ClientName ?? "Client";
        ClientAddress = detail.DeliveryLandmark ?? (accepted ? "Adresse écrite non précisée" : "Quartier communiqué après acceptation");
        CanNavigateClient = accepted && detail.DeliveryLatitude is not null && detail.DeliveryLongitude is not null;
        CanCallClient = accepted && !string.IsNullOrWhiteSpace(detail.ClientPhone);
        ClientHint = !accepted
            ? "Le téléphone et la position du client s'affichent quand vous acceptez la mission."
            : CanNavigateClient ? null : "Position non fournie, appelez le client.";

        Lines.Clear();
        foreach (var line in detail.Lines)
        {
            Lines.Add(new MissionLineItem($"{line.Quantity} × {line.ProductName}", DriverTexts.Volume(line.VolumeCl)));
        }

        PaymentLine = DriverTexts.PaymentLine(m);
        IsSettled = m.CashToCollect == 0 && m.IsPaid;
        MainAction = Step switch
        {
            0 => "Accepter la mission",
            1 => "J'ai récupéré la commande",
            2 when _outcomePending => null, // déjà confirmée sur le téléphone : envoi automatique au retour du réseau
            2 => "Je suis chez le client",
            _ => null,
        };
        CanAbandon = Step == 1;
        IsLoaded = true;
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync(quiet: false);

    /// <summary>
    /// « Je ne peux plus faire cette mission » : motif, confirmation, puis la mission est reproposée aux autres livreurs
    /// (la commande garde son état, le client est prévenu) et le livreur revient à la liste des missions.
    /// </summary>
    [RelayCommand]
    private async Task AbandonAsync()
    {
        var picked = await Shell.Current.DisplayActionSheetAsync("Pourquoi ne pouvez-vous plus faire cette mission ?", "Annuler", null,
            AbandonReasons.Select(r => r.Label).ToArray());
        var choice = AbandonReasons.FirstOrDefault(r => r.Label == picked);
        if (choice.Label is null)
        {
            return;
        }

        var confirmed = await Shell.Current.DisplayAlertAsync("Abandonner la mission ?",
            $"La mission {_reference} sera proposée aux autres livreurs. Vous ne pourrez plus la reprendre.", "Abandonner", "Garder la mission");
        if (!confirmed)
        {
            return;
        }

        var abandoned = await RunAsync(() => DriverSpace.AbandonMissionAsync(_reference, new AbandonMissionRequest(choice.Reason)));
        if (abandoned is not null)
        {
            await Toast.Make($"Mission {_reference} abandonnée : elle est proposée aux autres livreurs.").Show();
            await Shell.Current.GoToAsync("..");
        }
        else
        {
            await LoadAsync(quiet: true); // déjà récupérée entre-temps : l'écran se met à jour
        }
    }

    /// <summary>Bouton du bas : accepter, « J'ai récupéré la commande » (étape 2), puis écran Remise (étape 3).</summary>
    [RelayCommand]
    private async Task MainActionAsync()
    {
        switch (Step)
        {
            case 0:
                var accepted = await RunAsync(() => DriverSpace.AcceptMissionAsync(_reference));
                if (accepted is not null)
                {
                    await Toast.Make($"Mission {_reference} acceptée : direction le magasin.").Show();
                    Show(accepted);
                }
                else
                {
                    await LoadAsync(quiet: true);
                }

                break;
            case 1:
                var pickedUp = await RunAsync(() => DriverSpace.PickUpAsync(_reference));
                if (pickedUp is not null)
                {
                    Show(pickedUp);
                }

                break;
            case 2:
                // La mission déjà chargée est passée à l'écran Remise : il s'ouvre même si le réseau coupe chez le client.
                await HandoverViewModel.OpenAsync(_reference, _detail);
                break;
        }
    }

    [RelayCommand]
    private Task NavigateStoreAsync() =>
        _detail is { } d ? OpenDirectionsAsync(d.StoreLatitude, d.StoreLongitude) : Task.CompletedTask;

    [RelayCommand]
    private Task NavigateClientAsync() =>
        _detail is { DeliveryLatitude: { } lat, DeliveryLongitude: { } lng } ? OpenDirectionsAsync(lat, lng) : Task.CompletedTask;

    [RelayCommand]
    private Task CallStoreAsync() => CallAsync("Appeler le magasin", _detail?.StorePhone);

    [RelayCommand]
    private Task CallClientAsync() => CallAsync("Appeler le client", _detail?.ClientPhone);

    /// <summary>Itinéraire dans Google Maps (hors de l'app), ou le navigateur s'il n'est pas installé.</summary>
    private async Task OpenDirectionsAsync(double latitude, double longitude)
    {
        var uri = DriverTexts.Directions(latitude, longitude);
        try
        {
            await Launcher.Default.OpenAsync(uri);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Ouverture de Google Maps impossible");
            await Shell.Current.DisplayAlertAsync("Naviguer", "Impossible d'ouvrir Google Maps sur ce téléphone.", "OK");
        }
    }

    private static async Task CallAsync(string title, string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return;
        }

        if (PhoneDialer.Default.IsSupported)
        {
            PhoneDialer.Default.Open(phone);
        }
        else
        {
            await Shell.Current.DisplayAlertAsync(title, phone, "OK");
        }
    }
}
