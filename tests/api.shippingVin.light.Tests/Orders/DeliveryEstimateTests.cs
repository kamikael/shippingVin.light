using api.shippingVin.light.Drivers;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Stores;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Orders;

/// <summary>« Livraison estimée 18 h 40 – 18 h 50 » (écran 11 Suivi) : plage de 10 min, sans GPS.</summary>
public sealed class DeliveryEstimateTests
{
    private static readonly DateTime SixPm = new(2026, 12, 29, 17, 0, 0, DateTimeKind.Utc); // 18 h à Douala

    [Fact]
    public void Nothing_before_the_mobile_money_payment()
    {
        var order = Order(OrderStatus.AwaitingPayment, PaymentMethod.MtnMobileMoney, driverAcceptedAt: SixPm);

        Assert.Null(DeliveryEstimate.For(order));
    }

    [Fact]
    public void Nothing_before_a_driver_accepts_a_cash_order()
    {
        var order = Order(OrderStatus.AcceptedByStore, PaymentMethod.CashOnDelivery);
        order.Deliveries.Clear();

        Assert.Null(DeliveryEstimate.For(order));
    }

    [Fact]
    public void Paid_order_payment_time_plus_store_and_driver_times_rounded_to_ten_minutes()
    {
        var order = Order(OrderStatus.Preparing, PaymentMethod.MtnMobileMoney, driverAcceptedAt: SixPm, paidAt: SixPm.AddMinutes(3));

        // 18 h 03 + 10 (magasin) + 20 (livreur) = 18 h 33 → 18 h 30 – 18 h 40
        Assert.Equal((SixPm.AddMinutes(30), SixPm.AddMinutes(40)), DeliveryEstimate.For(order));
    }

    [Fact]
    public void Cash_order_starts_when_the_driver_accepts()
    {
        var order = Order(OrderStatus.Preparing, PaymentMethod.CashOnDelivery, driverAcceptedAt: SixPm.AddMinutes(12));

        // 18 h 12 + 10 + 20 = 18 h 42 → 18 h 40 – 18 h 50
        Assert.Equal((SixPm.AddMinutes(40), SixPm.AddMinutes(50)), DeliveryEstimate.For(order));
    }

    [Fact]
    public void Ready_then_picked_up_order_counts_only_the_driver_time()
    {
        var order = Order(OrderStatus.ReadyForPickup, PaymentMethod.CashOnDelivery, driverAcceptedAt: SixPm);
        order.ReadyAt = SixPm.AddMinutes(21);
        Assert.Equal((SixPm.AddMinutes(40), SixPm.AddMinutes(50)), DeliveryEstimate.For(order)); // 18 h 21 + 20 = 18 h 41

        order.Status = OrderStatus.InDelivery;
        order.Deliveries[0].PickedUpAt = SixPm.AddMinutes(32); // « J'ai récupéré la commande »
        Assert.Equal((SixPm.AddMinutes(50), SixPm.AddMinutes(60)), DeliveryEstimate.For(order)); // 18 h 52 → 18 h 50 – 19 h
    }

    [Theory]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.DeliveryFailed)]
    [InlineData(OrderStatus.Cancelled)]
    public void Nothing_once_the_order_is_over(OrderStatus status)
    {
        Assert.Null(DeliveryEstimate.For(Order(status, PaymentMethod.CashOnDelivery, driverAcceptedAt: SixPm)));
    }

    [Fact]
    public void Averages_ignore_negative_durations_and_cap_forgotten_orders()
    {
        Assert.Equal(15, DeliveryEstimate.Average([TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(20), TimeSpan.FromMinutes(-5)]));
        Assert.Equal(125, DeliveryEstimate.Average([TimeSpan.FromMinutes(10), TimeSpan.FromHours(30)])); // 30 h comptées 240 min
        Assert.Null(DeliveryEstimate.Average([]));
    }

    private static Order Order(OrderStatus status, PaymentMethod method, DateTime? driverAcceptedAt = null, DateTime? paidAt = null) => new()
    {
        Status = status,
        PaymentMethod = method,
        DriverAcceptedAt = driverAcceptedAt,
        PaidAt = paidAt,
        Store = new Store { AveragePreparationMinutes = 10 },
        Deliveries =
        [
            new Delivery
            {
                Status = status is OrderStatus.Delivered ? DeliveryStatus.Delivered : DeliveryStatus.Accepted,
                AcceptedAt = driverAcceptedAt ?? SixPm,
                Driver = new Driver { AverageDeliveryMinutes = 20 },
            },
        ],
    };
}
