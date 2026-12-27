using mobile.shippingVin.light.ViewModels.Orders;
using mobile.shippingVin.light.ViewModels.Store;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.StoreOrders;

public enum BadgeTone
{
    Gold,
    Neutral,
    Success,
    Danger,
}

/// <summary>Textes des commandes vues par le magasin (accueil, onglets, détail).</summary>
public static class StoreOrderTexts
{
    public static string Status(OrderStatus status) => status switch
    {
        OrderStatus.Placed => "À accepter",
        OrderStatus.AcceptedByStore => "Recherche d'un livreur",
        OrderStatus.AwaitingPayment => "Attente du paiement",
        OrderStatus.PaymentReview => "Paiement en vérification",
        OrderStatus.Paid or OrderStatus.Preparing => "À préparer",
        OrderStatus.ReadyForPickup => "Prête",
        OrderStatus.InDelivery => "En livraison",
        OrderStatus.Delivered => "Livrée",
        OrderStatus.RejectedByStore => "Refusée",
        OrderStatus.Cancelled => "Annulée",
        OrderStatus.Expired => "Expirée",
        OrderStatus.DeliveryFailed => "Livraison échouée",
        _ => status.ToString(),
    };

    public static BadgeTone Tone(OrderStatus status) => status switch
    {
        OrderStatus.Placed or OrderStatus.Paid or OrderStatus.Preparing => BadgeTone.Gold,
        OrderStatus.ReadyForPickup or OrderStatus.InDelivery or OrderStatus.Delivered => BadgeTone.Success,
        OrderStatus.RejectedByStore or OrderStatus.DeliveryFailed => BadgeTone.Danger,
        _ => BadgeTone.Neutral,
    };

    /// <summary>« Mobile Money » / « À la livraison ».</summary>
    public static string Payment(PaymentMethod method) => OrderTexts.IsMobileMoney(method) ? "Mobile Money" : "À la livraison";

    /// <summary>Ligne d'aide sous la commande (« Livreur trouvé · ne pas préparer avant le paiement »).</summary>
    public static string? Help(StoreOrderSummaryResponse o)
    {
        var driver = o.DriverName ?? "le livreur";
        return o.Status switch
        {
            OrderStatus.AcceptedByStore => "Ne préparez pas encore : nous cherchons un livreur",
            OrderStatus.AwaitingPayment => "Livreur trouvé · ne pas préparer avant le paiement",
            OrderStatus.PaymentReview => "Paiement en vérification · ne pas préparer",
            OrderStatus.Paid or OrderStatus.Preparing when OrderTexts.IsMobileMoney(o.PaymentMethod) => $"Payée · livreur {driver} en route vers vous",
            OrderStatus.Paid or OrderStatus.Preparing => $"À encaisser à la livraison · livreur {driver} en route vers vous",
            OrderStatus.ReadyForPickup => $"Prête · en attente de {driver}",
            OrderStatus.InDelivery => $"{(o.DriverName ?? "Le livreur")} est en route vers le client",
            _ => null,
        };
    }

    /// <summary>Consigne du détail (« Le client paiera par Mobile Money une fois un livreur trouvé… »).</summary>
    public static string Instruction(StoreOrderSummaryResponse o) => o.Status switch
    {
        OrderStatus.Placed when OrderTexts.IsMobileMoney(o.PaymentMethod) =>
            "Le client paiera par Mobile Money une fois un livreur trouvé. Préparez la commande seulement quand elle passe « À préparer ».",
        OrderStatus.Placed =>
            "Le client paiera en espèces au livreur. Préparez la commande seulement quand elle passe « À préparer ».",
        OrderStatus.AcceptedByStore or OrderStatus.AwaitingPayment or OrderStatus.PaymentReview =>
            "Ne préparez pas encore : la commande passera « À préparer » dès que le livreur et le paiement sont confirmés.",
        OrderStatus.Paid or OrderStatus.Preparing =>
            "Préparez les articles puis touchez « Marquer comme prête » : le livreur est prévenu.",
        OrderStatus.ReadyForPickup => "Commande prête : remettez-la au livreur à son arrivée.",
        _ => "Cette commande est terminée.",
    };

    /// <summary>« il y a 1 min » pour les nouvelles, « 18 h 01 » ensuite.</summary>
    public static string When(DateTime createdAt, DateTimeOffset now, bool relative)
    {
        var at = DateTime.SpecifyKind(createdAt, DateTimeKind.Utc);
        if (!relative)
        {
            return OrderTexts.Time(at);
        }

        var minutes = (int)Math.Max(0, (now.UtcDateTime - at).TotalMinutes);
        return minutes switch
        {
            < 1 => "à l'instant",
            < 60 => $"il y a {minutes} min",
            _ => OrderTexts.Time(at),
        };
    }

    public static string Amount(decimal amount) => Formats.Fcfa(amount);

    public static string Articles(int count) => OrderTexts.Articles(count);

    public static IReadOnlyList<(OrderRejectionReason Reason, string Label)> RejectionReasons { get; } =
    [
        (OrderRejectionReason.OutOfStock, "Produit en rupture de stock"),
        (OrderRejectionReason.QuantityUnavailable, "Quantité demandée indisponible"),
        (OrderRejectionReason.StoreClosed, "Magasin sur le point de fermer"),
        (OrderRejectionReason.Other, "Autre motif"),
    ];
}

/// <summary>Commande dans les listes du magasin (accueil, onglets).</summary>
public sealed class StoreOrderItem(StoreOrderSummaryResponse order, DateTimeOffset now)
{
    public StoreOrderSummaryResponse Order { get; } = order;
    public string Reference { get; } = order.Reference;
    public string When { get; } = StoreOrderTexts.When(order.CreatedAt, now, relative: order.Status == OrderStatus.Placed);
    public string Status { get; } = StoreOrderTexts.Status(order.Status);
    public BadgeTone Tone { get; } = StoreOrderTexts.Tone(order.Status);
    public bool IsGold => Tone == BadgeTone.Gold;
    public bool IsNeutral => Tone == BadgeTone.Neutral;
    public bool IsSuccess => Tone == BadgeTone.Success;
    public bool IsDanger => Tone == BadgeTone.Danger;
    public string Payment { get; } = StoreOrderTexts.Payment(order.PaymentMethod);
    public bool IsCash { get; } = !OrderTexts.IsMobileMoney(order.PaymentMethod);
    public bool IsNew { get; } = order.Status == OrderStatus.Placed;
    public string Summary { get; } = $"{StoreOrderTexts.Articles(order.ItemCount)} · ";
    public string Amount { get; } = StoreOrderTexts.Amount(order.Amount);
    public string LinesText { get; } = string.Join("\n", order.Lines.Select(l => $"{l.Quantity} × {l.ProductName}"));
    public string? Help { get; } = StoreOrderTexts.Help(order);
    public bool HasHelp => Help is not null;
    public bool CanMarkReady { get; } = order.Status is OrderStatus.Preparing;
}
