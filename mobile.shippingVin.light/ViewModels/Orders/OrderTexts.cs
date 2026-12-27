using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.ViewModels.Orders;

/// <summary>Textes communs aux écrans de commande (08 à 11).</summary>
public static class OrderTexts
{
    public static bool IsMobileMoney(PaymentMethod method) => method is PaymentMethod.MtnMobileMoney or PaymentMethod.OrangeMoney;

    public static string PaymentLabel(PaymentMethod method) => method switch
    {
        PaymentMethod.MtnMobileMoney => "MTN Mobile Money",
        PaymentMethod.OrangeMoney => "Orange Money",
        _ => "Paiement à la livraison",
    };

    /// <summary>Nom court dans les consignes : « Ouvrez la notification MTN MoMo reçue ».</summary>
    public static string OperatorShort(PaymentMethod method) => method == PaymentMethod.OrangeMoney ? "Orange Money" : "MTN MoMo";

    /// <summary>« 18 h 04 » à l'heure du téléphone (l'API envoie des dates UTC).</summary>
    public static string Time(DateTime at) => DateTime.SpecifyKind(at, DateTimeKind.Utc).ToLocalTime().ToString("HH' h 'mm");

    /// <summary>« 6 77 •• •• 12 » : numéro du compte masqué.</summary>
    public static string MaskedPhone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
        if (digits.StartsWith("237", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = digits[3..];
        }

        return digits.Length == 9 ? $"{digits[0]} {digits[1..3]} •• •• {digits[7..]}" : "votre numéro";
    }

    /// <summary>« Paul M. » : prénom et initiale du livreur.</summary>
    public static string ShortName(string fullName)
    {
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2 ? fullName : $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.";
    }

    public static string Articles(int count) => count > 1 ? $"{count} articles" : $"{count} article";

    public static int ItemCount(OrderResponse order) => order.Lines.Sum(l => l.Quantity);

    /// <summary>Commande terminée sans être livrée : refusée, annulée, expirée.</summary>
    public static bool IsStopped(OrderStatus status) =>
        status is OrderStatus.RejectedByStore or OrderStatus.Cancelled or OrderStatus.Expired or OrderStatus.DeliveryFailed;

    /// <summary>La commande a passé l'étape de paiement (ou n'en a pas besoin) : place au suivi (écran 11).</summary>
    public static bool IsInProgress(OrderStatus status) =>
        status is OrderStatus.Paid or OrderStatus.PaymentReview or OrderStatus.Preparing or OrderStatus.ReadyForPickup
            or OrderStatus.InDelivery or OrderStatus.Delivered;

    public static string StoppedTitle(OrderStatus status) => status switch
    {
        OrderStatus.RejectedByStore => "Le magasin a refusé la commande",
        OrderStatus.Expired => "Votre commande a expiré",
        OrderStatus.DeliveryFailed => "La livraison n'a pas pu se faire",
        _ => "Commande annulée",
    };
}

public enum StepState
{
    Done,
    Current,
    Todo,
}

/// <summary>Une étape de la frise (écrans 08b et 11).</summary>
public sealed record OrderStep(string Title, string? Detail, StepState State)
{
    public bool IsDone => State == StepState.Done;
    public bool IsCurrent => State == StepState.Current;
    public bool IsTodo => State == StepState.Todo;
    public bool HasDetail => !string.IsNullOrEmpty(Detail);
}

/// <summary>
/// Frise de la commande : envoyée, acceptée par le magasin, livreur trouvé, paiement (Mobile Money seulement),
/// en préparation, en cours de livraison, livrée. L'étape en cours est mise en avant.
/// </summary>
public static class OrderSteps
{
    public static IReadOnlyList<OrderStep> For(OrderResponse o, bool storeInDetail)
    {
        var mobileMoney = OrderTexts.IsMobileMoney(o.PaymentMethod);
        var steps = new List<OrderStep>
        {
            new("Commande envoyée", OrderTexts.Time(o.CreatedAt), StepState.Done),
        };

        steps.Add(o.StoreAcceptedAt is { } accepted
            ? new("Acceptée par le magasin", storeInDetail ? $"{OrderTexts.Time(accepted)} · {o.StoreName}" : OrderTexts.Time(accepted), StepState.Done)
            : new("Acceptée par le magasin", o.Status == OrderStatus.Placed ? "En attente de la réponse du magasin" : null,
                o.Status == OrderStatus.Placed ? StepState.Current : StepState.Todo));

        steps.Add(o.DriverAcceptedAt is { } found
            ? new("Livreur trouvé", o.Driver is { } d ? $"{OrderTexts.Time(found)} · {OrderTexts.ShortName(d.FullName)}" : OrderTexts.Time(found), StepState.Done)
            : new("Livreur trouvé", o.Status == OrderStatus.AcceptedByStore ? "Recherche d'un livreur près du magasin" : null,
                o.Status == OrderStatus.AcceptedByStore ? StepState.Current : StepState.Todo));

        if (mobileMoney)
        {
            steps.Add(o.PaidAt is { } paid
                ? new("Paiement reçu", $"{OrderTexts.Time(paid)} · {OrderTexts.PaymentLabel(o.PaymentMethod)}", StepState.Done)
                : o.Status switch
                {
                    OrderStatus.AwaitingPayment => new("Paiement", "En attente de votre paiement", StepState.Current),
                    OrderStatus.PaymentReview => new("Paiement", "Paiement en vérification", StepState.Current),
                    _ => new("Paiement", null, StepState.Todo),
                });
        }

        steps.Add(new("En préparation", o.Status switch
            {
                OrderStatus.Preparing => "Le magasin prépare vos articles",
                OrderStatus.ReadyForPickup => "Commande prête : le livreur vient la chercher",
                _ => null,
            },
            o.Status switch
            {
                OrderStatus.Preparing or OrderStatus.ReadyForPickup => StepState.Current,
                OrderStatus.InDelivery or OrderStatus.Delivered or OrderStatus.DeliveryFailed => StepState.Done,
                _ => StepState.Todo,
            }));
        steps.Add(new("En cours de livraison", o.Status == OrderStatus.InDelivery ? "Le livreur arrive" : null,
            o.Status switch
            {
                OrderStatus.InDelivery => StepState.Current,
                OrderStatus.Delivered => StepState.Done,
                _ => StepState.Todo,
            }));
        steps.Add(o.DeliveredAt is { } delivered
            ? new("Livrée", OrderTexts.Time(delivered), StepState.Done)
            : new("Livrée", null, StepState.Todo));

        if (OrderTexts.IsStopped(o.Status))
        {
            // Commande arrêtée : rien n'est « en cours ».
            return steps.Select(s => s.State == StepState.Current ? s with { State = StepState.Todo, Detail = null } : s).ToList();
        }

        return steps;
    }
}
