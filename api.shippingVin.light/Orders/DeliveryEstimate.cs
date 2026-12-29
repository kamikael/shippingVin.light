using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// « Livraison estimée 18 h 40 – 18 h 50 » (écran 11 Suivi), sans GPS. Récupérée : heure de récupération + durée du livreur ;
/// prête : heure « prête » + durée du livreur ; sinon heure de paiement (ou d'acceptation du livreur, paiement à la livraison)
/// + durée du magasin + durée du livreur. Arrondie à une plage de 10 min. Rien tant que la commande n'est pas payée (Mobile
/// Money) ou acceptée par un livreur (paiement à la livraison), ni une fois terminée.
/// </summary>
public static class DeliveryEstimate
{
    public const int DefaultPreparationMinutes = 15;
    public const int DefaultDeliveryMinutes = 25;

    /// <summary>Moyennes automatiques : sur les 20 dernières commandes du magasin / livraisons du livreur.</summary>
    public const int AverageWindow = 20;

    private const int MaxMinutes = 240; // une valeur aberrante (commande oubliée) ne fausse pas tout
    private static readonly TimeSpan Slot = TimeSpan.FromMinutes(10);

    /// <summary>Store, Deliveries et leur Driver doivent être chargés.</summary>
    public static (DateTime From, DateTime To)? For(Order order)
    {
        if (order.Status is not (OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.ReadyForPickup or OrderStatus.InDelivery)
            || order.CurrentDelivery is not { IsInProgress: true, Driver: { } driver } delivery)
        {
            return null;
        }

        var driverTime = TimeSpan.FromMinutes(driver.AverageDeliveryMinutes);
        DateTime arrival;
        if ((delivery.PickedUpAt ?? order.ReadyAt) is { } leftOrReady)
        {
            arrival = leftOrReady + driverTime;
        }
        else if (PreparationStart(order.PaymentMethod, order.PaidAt, order.DriverAcceptedAt) is { } started)
        {
            arrival = started + TimeSpan.FromMinutes(order.Store.AveragePreparationMinutes) + driverTime;
        }
        else
        {
            return null;
        }

        var from = new DateTime(arrival.Ticks - arrival.Ticks % Slot.Ticks, DateTimeKind.Utc); // 18 h 43 → 18 h 40 – 18 h 50
        return (from, from + Slot);
    }

    /// <summary>
    /// Début de la préparation : paiement (Mobile Money) ou acceptation du livreur (paiement à la livraison, dont PaidAt
    /// n'est rempli qu'à la remise).
    /// </summary>
    public static DateTime? PreparationStart(PaymentMethod method, DateTime? paidAt, DateTime? driverAcceptedAt) =>
        OrderStateMachine.IsMobileMoney(method) ? paidAt : driverAcceptedAt;

    /// <summary>Moyenne arrondie (minutes) des durées positives ; null s'il n'y en a aucune.</summary>
    public static int? Average(IEnumerable<TimeSpan> durations)
    {
        var minutes = durations.Where(d => d > TimeSpan.Zero).Select(d => Math.Min(d.TotalMinutes, MaxMinutes)).ToList();
        return minutes.Count == 0 ? null : Math.Max(1, (int)Math.Round(minutes.Average(), MidpointRounding.AwayFromZero));
    }
}
