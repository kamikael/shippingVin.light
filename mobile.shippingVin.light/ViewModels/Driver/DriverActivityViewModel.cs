using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using mobile.shippingVin.light.Services;
using mobile.shippingVin.light.Services.Driver;
using mobile.shippingVin.light.Services.Orders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>Onglets « En cours » (missions acceptées) et « Historique » (livraisons du jour) : cartes qui ouvrent la mission.</summary>
public abstract partial class DriverActivityViewModel(IDriverSpaceApi driverSpace, OrderUpdates updates, MissionOutbox outbox, IApiErrorPresenter errors)
    : DriverLiveViewModel(driverSpace, updates, outbox, errors)
{
    public ObservableCollection<MissionCard> Missions { get; } = [];

    [ObservableProperty] public partial bool IsLoaded { get; set; }
    [ObservableProperty] public partial bool IsEmpty { get; set; }
    [ObservableProperty] public partial string Title { get; set; } = "";

    protected abstract IReadOnlyList<MissionSummaryResponse> Pick(DriverMissionsResponse missions);

    protected abstract string TitleFor(int count);

    protected override async Task LoadAsync(bool quiet)
    {
        var missions = quiet ? await QuietAsync(() => DriverSpace.GetMissionsAsync()) : await RunAsync(() => DriverSpace.GetMissionsAsync());
        if (missions is null)
        {
            return;
        }

        // Remise ou échec gardé hors réseau : déjà terminée pour le livreur, en attente d'envoi.
        var pending = await Outbox.PendingReferencesAsync();
        Missions.Clear();
        foreach (var mission in Pick(missions).Where(m => !pending.Contains(m.Reference)))
        {
            Missions.Add(new MissionCard(mission));
        }

        IsEmpty = Missions.Count == 0;
        Title = TitleFor(Missions.Count);
        IsLoaded = true;
    }

    [RelayCommand]
    private Task RetryAsync() => LoadAsync(quiet: false);

    [RelayCommand]
    private Task OpenAsync(MissionCard card) => MissionViewModel.OpenAsync(card.Reference);
}

/// <summary>« En cours » : la mission acceptée (récupérer, livrer).</summary>
public sealed class DriverCurrentViewModel(IDriverSpaceApi driverSpace, OrderUpdates updates, MissionOutbox outbox, IApiErrorPresenter errors)
    : DriverActivityViewModel(driverSpace, updates, outbox, errors)
{
    protected override IReadOnlyList<MissionSummaryResponse> Pick(DriverMissionsResponse missions) => missions.Current;

    protected override string TitleFor(int count) => count switch
    {
        0 => "Aucune mission en cours",
        1 => "1 mission en cours",
        var n => $"{n} missions en cours",
    };
}

/// <summary>« Historique » : livraisons du jour (livrées, échouées, annulées).</summary>
public sealed class DriverHistoryViewModel(IDriverSpaceApi driverSpace, OrderUpdates updates, MissionOutbox outbox, IApiErrorPresenter errors)
    : DriverActivityViewModel(driverSpace, updates, outbox, errors)
{
    protected override IReadOnlyList<MissionSummaryResponse> Pick(DriverMissionsResponse missions) => missions.DoneToday;

    protected override string TitleFor(int count) => count switch
    {
        0 => "Aucune livraison aujourd'hui",
        1 => "1 livraison aujourd'hui",
        var n => $"{n} livraisons aujourd'hui",
    };
}
