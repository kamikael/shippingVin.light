using System.Globalization;
using admin.shippingVin.light.Components.Shared;
using shared.shippingVin.light.Enums;

namespace admin.shippingVin.light.Services;

/// <summary>Libellés et couleurs de la page A4 « Commandes et paiements » (badges Paiement et Statut).</summary>
public static class OrderLabels
{
    private static readonly CultureInfo French = CultureInfo.GetCultureInfo("fr-FR");

    public static (string Label, BadgeTone Tone) Status(OrderStatus status) => status switch
    {
        OrderStatus.Placed => ("À accepter", BadgeTone.Warning),
        OrderStatus.AcceptedByStore => ("Recherche livreur", BadgeTone.Neutral),
        OrderStatus.AwaitingPayment => ("Attente paiement", BadgeTone.Neutral),
        OrderStatus.PaymentReview => ("Paiement à vérifier", BadgeTone.Danger),
        OrderStatus.Paid or OrderStatus.Preparing => ("En préparation", BadgeTone.Progress),
        OrderStatus.ReadyForPickup => ("Prête", BadgeTone.Progress),
        OrderStatus.InDelivery => ("En livraison", BadgeTone.Progress),
        OrderStatus.Delivered => ("Livrée", BadgeTone.Success),
        OrderStatus.RejectedByStore => ("Refusée", BadgeTone.Danger),
        OrderStatus.Cancelled => ("Annulée", BadgeTone.Neutral),
        OrderStatus.Expired => ("Expirée", BadgeTone.Neutral),
        OrderStatus.DeliveryFailed => ("Livraison échouée", BadgeTone.Danger),
        _ => (status.ToString(), BadgeTone.Neutral),
    };

    /// <summary>« Refusée par le magasin » (panneau de détail).</summary>
    public static string LongStatus(OrderStatus status) => status switch
    {
        OrderStatus.RejectedByStore => "Refusée par le magasin",
        _ => Status(status).Label,
    };

    public static string Operator(PaymentMethod method) => method switch
    {
        PaymentMethod.MtnMobileMoney => "MTN MoMo",
        PaymentMethod.OrangeMoney => "Orange",
        _ => "À la livraison",
    };

    /// <summary>« MTN MoMo · payé », « Orange · à venir », « À la livraison ».</summary>
    public static (string Label, BadgeTone Tone) Payment(PaymentMethod method, PaymentStatus status)
    {
        if (method == PaymentMethod.CashOnDelivery)
        {
            return status == PaymentStatus.Paid ? ("À la livraison · encaissé", BadgeTone.Success) : ("À la livraison", BadgeTone.Outline);
        }

        var name = Operator(method);
        return status switch
        {
            PaymentStatus.Paid => ($"{name} · payé", BadgeTone.Success),
            PaymentStatus.AwaitingConfirmation => ($"{name} · en attente", BadgeTone.Outline),
            PaymentStatus.Failed or PaymentStatus.Expired => ($"{name} · échoué", BadgeTone.Outline),
            PaymentStatus.RefundPending => ($"{name} · à rembourser", BadgeTone.Danger),
            PaymentStatus.Refunded => ($"{name} · remboursé", BadgeTone.Neutral),
            _ => ($"{name} · à venir", BadgeTone.Outline),
        };
    }

    public static string Money(decimal amount) => $"{amount.ToString("N0", French)} F";

    /// <summary>« 18 h 20 » aujourd'hui, sinon « 1 déc. » (heure du Cameroun, comme le reste du back-office).</summary>
    public static string When(DateTime utc, DateTime nowUtc)
    {
        var local = Cameroon(utc);
        return local.Date == Cameroon(nowUtc).Date ? local.ToString("HH' h 'mm", French) : local.ToString("d MMM", French);
    }

    private static DateTimeOffset Cameroon(DateTime utc) =>
        new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)).ToOffset(TimeSpan.FromHours(1));
}
