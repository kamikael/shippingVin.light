using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

public static class OrderMapping
{
    /// <summary>Vue client : sans la commission (donnée interne plateforme / magasin). Lines, Store et Driver doivent être chargés.</summary>
    public static OrderResponse ToClientResponse(this Order order)
    {
        return new OrderResponse(
            order.Reference,
            order.Status,
            order.StoreId,
            order.Store.Name,
            order.Store.PhoneNumber,
            order.PaymentMethod,
            order.Subtotal,
            order.DeliveryFee,
            order.Total,
            order.Lines.OrderBy(l => l.ProductName).ThenBy(l => l.ProductId)
                .Select(l => new OrderLineResponse(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal)).ToList(),
            new DeliveryAddressResponse(order.DeliveryLatitude, order.DeliveryLongitude, order.DeliveryLandmark, order.DeliveryPhone),
            order.RejectionReason,
            order.CreatedAt,
            order.StoreAcceptedAt,
            order.DriverAcceptedAt,
            order.PaidAt,
            order.DeliveredAt,
            OrderStateMachine.CanCancelByClient(order.Status),
            OrderStateMachine.CanChangeDeliveryLocation(order.Status),
            OrderStateMachine.CanPay(order.Status),
            OrderStateMachine.CanChangePaymentMethod(order.Status),
            order.Status is OrderStatus.RejectedByStore or OrderStatus.Expired,
            PaymentStatusOf(order),
            DeliveryStatusOf(order),
            HistoryOf(order),
            order.Driver is { } driver ? new OrderDriverResponse(driver.User.FullName, driver.User.PhoneNumber ?? string.Empty) : null);
    }

    /// <summary>
    /// Paiement de la commande : payé dès PaidAt ; sinon la dernière tentative Mobile Money (en attente de validation,
    /// refusée…) ; annulé si la commande s'arrête avant paiement. Payments doit être chargé.
    /// </summary>
    public static PaymentStatus PaymentStatusOf(Order order) => order switch
    {
        { PaidAt: not null } => PaymentStatus.Paid,
        { Status: OrderStatus.AwaitingPayment or OrderStatus.PaymentReview } when order.Payments.Count > 0
            => order.Payments.MaxBy(p => p.CreatedAt)!.Status,
        { Status: OrderStatus.RejectedByStore or OrderStatus.Cancelled or OrderStatus.Expired or OrderStatus.DeliveryFailed } => PaymentStatus.Cancelled,
        _ => PaymentStatus.Pending,
    };

    /// <summary>Étape de la livraison, à partir de l'accord du magasin (null avant, ou si le magasin a refusé).</summary>
    public static DeliveryStatus? DeliveryStatusOf(Order order) => order.Status switch
    {
        OrderStatus.AcceptedByStore => DeliveryStatus.SearchingDriver,
        OrderStatus.AwaitingPayment or OrderStatus.Paid or OrderStatus.Preparing or OrderStatus.ReadyForPickup => DeliveryStatus.DriverAssigned,
        OrderStatus.InDelivery => DeliveryStatus.InTransit,
        OrderStatus.Delivered => DeliveryStatus.Delivered,
        OrderStatus.DeliveryFailed => DeliveryStatus.Failed,
        OrderStatus.Cancelled or OrderStatus.Expired when order.StoreAcceptedAt is not null => DeliveryStatus.Cancelled,
        _ => null,
    };

    /// <summary>
    /// Historique reconstitué à partir des dates de la commande (création, accord du magasin, accord du livreur,
    /// paiement, livraison) ; le statut actuel termine la liste s'il n'a pas de date propre (date : dernière modification).
    /// </summary>
    public static IReadOnlyList<OrderHistoryStepResponse> HistoryOf(Order order)
    {
        var steps = new List<(OrderStatus Status, DateTime At)> { (OrderStatus.Placed, order.CreatedAt) };
        if (order.StoreAcceptedAt is { } accepted)
        {
            steps.Add((OrderStatus.AcceptedByStore, accepted));
        }

        if (order.DriverAcceptedAt is { } driver)
        {
            // Mobile Money : en attente de paiement ; à la livraison : préparation directe.
            steps.Add((OrderStateMachine.IsMobileMoney(order.PaymentMethod) ? OrderStatus.AwaitingPayment : OrderStatus.Preparing, driver));
        }

        if (order.PaidAt is { } paid && order.PaidAt != order.DeliveredAt) // à la livraison : encaissé à la remise
        {
            steps.Add((OrderStatus.Paid, paid));
        }

        if (order.DeliveredAt is { } delivered)
        {
            steps.Add((OrderStatus.Delivered, delivered));
        }

        if (steps[^1].Status != order.Status)
        {
            steps.Add((order.Status, order.UpdatedAt));
        }

        return steps.Select(s => new OrderHistoryStepResponse(s.Status, OrderStatusLabels.Of(s.Status), s.At)).ToList();
    }
}
