using shared.shippingVin.light.Contracts.Orders;

namespace api.shippingVin.light.Orders;

public static class OrderMapping
{
    /// <summary>Vue client : sans la commission (donnée interne plateforme / magasin). Store et History doivent être chargés.</summary>
    public static OrderResponse ToClientResponse(this Order order) => new(
        order.Id,
        order.Reference,
        order.Status,
        order.StoreId,
        order.Store.Name,
        order.PaymentMethod,
        order.Subtotal,
        order.DeliveryFee,
        order.Total,
        order.Lines
            .OrderBy(l => l.ProductName)
            .Select(l => new OrderLineResponse(l.ProductId, l.ProductName, l.UnitPrice, l.Quantity, l.LineTotal))
            .ToList(),
        new DeliveryAddressResponse(order.DeliveryLatitude, order.DeliveryLongitude, order.DeliveryLandmark, order.DeliveryPhone),
        order.RejectionReason,
        order.CreatedAt,
        order.StoreAcceptedAt,
        order.DriverAcceptedAt,
        order.PaidAt,
        order.DeliveredAt,
        OrderStateMachine.CanCancelByClient(order.Status),
        OrderStateMachine.CanChangeDeliveryLocation(order.Status),
        order.History
            .OrderBy(h => h.At).ThenBy(h => h.Id)
            .Select(h => new OrderStatusChangeResponse(h.ToStatus, h.At, h.Reason))
            .ToList());
}
