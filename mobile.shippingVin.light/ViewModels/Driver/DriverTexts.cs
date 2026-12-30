using System.Globalization;
using mobile.shippingVin.light.ViewModels.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Driver;

/// <summary>Textes des écrans du livreur (Missions, En cours, Historique, Mission, Remise).</summary>
public static class DriverTexts
{
    /// <summary>Quartier : début de l'adresse (« Akwa, boulevard de la Liberté » → « Akwa »).</summary>
    public static string Area(string address) =>
        address.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault() ?? address;

    /// <summary>« Cave du Plateau, Akwa ».</summary>
    public static string StoreLine(MissionSummaryResponse m) => $"{m.StoreName}, {Area(m.StoreArea)}";

    /// <summary>« prête à 18 h 15 », « prête » (marquée par le magasin), ou rien.</summary>
    public static string? Ready(MissionSummaryResponse m) => m.ReadyBy is { } at
        ? m.IsReady ? $"prête depuis {OrderTexts.Time(at)}" : $"prête à {OrderTexts.Time(at)}"
        : null;

    public static string Items(int count) => count > 1 ? $"{count} articles" : $"{count} article";

    /// <summary>Badge de la carte : « Payée », « À encaisser 25 500 F » ou « Mobile Money » (pas encore payée).</summary>
    public static string Badge(MissionSummaryResponse m) => m.CashToCollect > 0
        ? $"À encaisser {Formats.Fcfa(m.CashToCollect)}"
        : m.IsPaid ? "Payée" : OrderTexts.OperatorShort(m.PaymentMethod);

    /// <summary>Ligne de paiement du détail : « Payée par MTN MoMo · rien à encaisser »…</summary>
    public static string PaymentLine(MissionSummaryResponse m) => m.CashToCollect > 0
        ? $"À encaisser : {Formats.Fcfa(m.CashToCollect)} en espèces"
        : m.IsPaid
            ? $"Payée par {OrderTexts.OperatorShort(m.PaymentMethod)} · rien à encaisser"
            : $"{OrderTexts.OperatorShort(m.PaymentMethod)} : en attente du paiement du client";

    /// <summary>Historique du jour : « Livrée », « Échouée », « Annulée ».</summary>
    public static string Outcome(MissionSummaryResponse m) => m.DeliveryStatus switch
    {
        DeliveryStatus.Delivered => "Livrée",
        DeliveryStatus.Failed => "Échouée",
        DeliveryStatus.Abandoned => "Annulée",
        _ => "En cours",
    };

    /// <summary>« 75 cl » ; vide si le volume n'est pas renseigné.</summary>
    public static string Volume(int? centilitres) => centilitres is { } cl ? $"{cl} cl" : "";

    /// <summary>Itinéraire Google Maps vers la position exacte (ouvre l'app si elle est installée, sinon le navigateur).</summary>
    public static Uri Directions(double latitude, double longitude) => new(string.Create(CultureInfo.InvariantCulture,
        $"https://www.google.com/maps/dir/?api=1&destination={latitude},{longitude}"));

    /// <summary>Étape de la mission : 0 proposée, 1 récupérer au magasin, 2 livrer au client, 3 terminée.</summary>
    public static int Step(MissionSummaryResponse m) => m.State switch
    {
        MissionState.Offered => 0,
        MissionState.Done => 3,
        _ when m.DeliveryStatus is DeliveryStatus.PickedUp or DeliveryStatus.AtCustomer => 2,
        _ => 1,
    };
}

/// <summary>Carte d'une mission (listes Missions, En cours, Historique).</summary>
public sealed class MissionCard(MissionSummaryResponse mission)
{
    public string Reference { get; } = mission.Reference;
    public string Badge { get; } = DriverTexts.Badge(mission);

    /// <summary>Badge bordeaux « À encaisser » ; sinon vert (« Payée ») ou neutre.</summary>
    public bool IsCash { get; } = mission.CashToCollect > 0;
    public bool IsPaid { get; } = mission.CashToCollect == 0 && mission.IsPaid;
    public bool IsPending { get; } = mission.CashToCollect == 0 && !mission.IsPaid;

    public string StoreLine { get; } = DriverTexts.StoreLine(mission);
    public string? Ready { get; } = DriverTexts.Ready(mission) is { } ready ? $"· {ready}" : null;
    public string ClientArea { get; } = mission.DeliveryArea ?? "Adresse à venir";
    public string Items { get; } = $"· {DriverTexts.Items(mission.ItemCount)}";
    public string Outcome { get; } = DriverTexts.Outcome(mission);
    public bool IsDelivered { get; } = mission.DeliveryStatus == DeliveryStatus.Delivered;
    public string Earning { get; } = $"Gain : {Formats.Fcfa(mission.DriverEarning)}";
}
