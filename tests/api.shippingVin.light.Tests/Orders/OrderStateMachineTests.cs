using api.shippingVin.light.Errors;
using api.shippingVin.light.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Orders;

/// <summary>
/// Toutes les paires (état de départ, état d'arrivée) pour chaque moyen de paiement : la table attendue est écrite
/// ici indépendamment du code, puis comparée à la machine à états. Toute transition hors table doit lever 409.
/// </summary>
public class OrderStateMachineTests
{
    private static readonly OrderStatus[] AllStatuses = Enum.GetValues<OrderStatus>();
    private static readonly PaymentMethod[] AllMethods = Enum.GetValues<PaymentMethod>();

    private static readonly (OrderStatus From, OrderStatus To)[] MobileMoneyRoute =
    [
        (OrderStatus.Placed, OrderStatus.AcceptedByStore),
        (OrderStatus.Placed, OrderStatus.RejectedByStore),
        (OrderStatus.Placed, OrderStatus.Cancelled),
        (OrderStatus.Placed, OrderStatus.Expired),
        (OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment),
        (OrderStatus.AcceptedByStore, OrderStatus.Cancelled),
        (OrderStatus.AcceptedByStore, OrderStatus.Expired),
        (OrderStatus.AwaitingPayment, OrderStatus.Paid),
        (OrderStatus.AwaitingPayment, OrderStatus.Cancelled),
        (OrderStatus.AwaitingPayment, OrderStatus.Expired),
        (OrderStatus.AwaitingPayment, OrderStatus.PaymentReview), // montant reçu différent : bloquée
        (OrderStatus.PaymentReview, OrderStatus.Paid), // décision d'un administrateur
        (OrderStatus.PaymentReview, OrderStatus.Cancelled),
        (OrderStatus.Paid, OrderStatus.Preparing),
        (OrderStatus.Preparing, OrderStatus.ReadyForPickup), // « Marquer comme prête »
        (OrderStatus.Preparing, OrderStatus.InDelivery),
        (OrderStatus.ReadyForPickup, OrderStatus.InDelivery),
        (OrderStatus.InDelivery, OrderStatus.Delivered),
        (OrderStatus.InDelivery, OrderStatus.DeliveryFailed),
    ];

    private static readonly (OrderStatus From, OrderStatus To)[] CashOnDeliveryRoute =
    [
        (OrderStatus.Placed, OrderStatus.AcceptedByStore),
        (OrderStatus.Placed, OrderStatus.RejectedByStore),
        (OrderStatus.Placed, OrderStatus.Cancelled),
        (OrderStatus.Placed, OrderStatus.Expired),
        (OrderStatus.AcceptedByStore, OrderStatus.Preparing),
        (OrderStatus.AcceptedByStore, OrderStatus.Cancelled),
        (OrderStatus.AcceptedByStore, OrderStatus.Expired),
        (OrderStatus.Preparing, OrderStatus.ReadyForPickup),
        (OrderStatus.Preparing, OrderStatus.InDelivery),
        (OrderStatus.ReadyForPickup, OrderStatus.InDelivery),
        (OrderStatus.InDelivery, OrderStatus.Delivered),
        (OrderStatus.InDelivery, OrderStatus.DeliveryFailed),
    ];

    private static (OrderStatus, OrderStatus)[] ExpectedFor(PaymentMethod method) =>
        method == PaymentMethod.CashOnDelivery ? CashOnDeliveryRoute : MobileMoneyRoute;

    public static TheoryData<PaymentMethod> Methods() => new(AllMethods);

    [Theory]
    [MemberData(nameof(Methods))]
    public void Every_pair_matches_the_expected_table(PaymentMethod method)
    {
        var expected = ExpectedFor(method).ToHashSet();
        var mismatches = new List<string>();

        foreach (var from in AllStatuses)
        {
            foreach (var to in AllStatuses)
            {
                var allowed = OrderStateMachine.CanTransition(from, to, method);
                if (allowed != expected.Contains((from, to)))
                {
                    mismatches.Add($"{from} → {to} : {(allowed ? "autorisée" : "refusée")} à tort");
                }
            }
        }

        Assert.Empty(mismatches);
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void Forbidden_transitions_throw_409(PaymentMethod method)
    {
        var expected = ExpectedFor(method).ToHashSet();

        foreach (var from in AllStatuses)
        {
            foreach (var to in AllStatuses.Where(to => !expected.Contains((from, to))))
            {
                var error = Assert.Throws<ApiException>(() => OrderStateMachine.EnsureCanTransition(from, to, method));
                Assert.Equal(409, error.StatusCode);
                Assert.Equal("invalid_transition", error.Code);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Methods))]
    public void Allowed_transitions_do_not_throw(PaymentMethod method)
    {
        foreach (var (from, to) in ExpectedFor(method))
        {
            OrderStateMachine.EnsureCanTransition(from, to, method);
        }
    }

    [Fact]
    public void Mobile_money_happy_path_reaches_delivered()
    {
        OrderStatus[] path =
        [
            OrderStatus.Placed, OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, OrderStatus.Paid,
            OrderStatus.Preparing, OrderStatus.InDelivery, OrderStatus.Delivered,
        ];

        AssertPath(path, PaymentMethod.OrangeMoney);
    }

    [Fact]
    public void Cash_on_delivery_skips_payment_steps()
    {
        OrderStatus[] path =
        [
            OrderStatus.Placed, OrderStatus.AcceptedByStore, OrderStatus.Preparing, OrderStatus.InDelivery, OrderStatus.Delivered,
        ];

        AssertPath(path, PaymentMethod.CashOnDelivery);
        Assert.False(OrderStateMachine.CanTransition(OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, PaymentMethod.CashOnDelivery));
    }

    [Theory]
    [InlineData(OrderStatus.Delivered)]
    [InlineData(OrderStatus.RejectedByStore)]
    [InlineData(OrderStatus.Cancelled)]
    [InlineData(OrderStatus.Expired)]
    [InlineData(OrderStatus.DeliveryFailed)]
    public void Final_states_have_no_exit(OrderStatus status)
    {
        Assert.True(OrderStateMachine.IsFinal(status));
        foreach (var method in AllMethods)
        {
            Assert.Empty(OrderStateMachine.AllowedTargets(status, method));
        }
    }

    [Theory]
    [InlineData(OrderStatus.Placed, true)]
    [InlineData(OrderStatus.AcceptedByStore, true)]
    [InlineData(OrderStatus.AwaitingPayment, true)]
    [InlineData(OrderStatus.Paid, false)]
    [InlineData(OrderStatus.Preparing, false)]
    [InlineData(OrderStatus.InDelivery, false)]
    [InlineData(OrderStatus.Delivered, false)]
    public void Client_can_cancel_only_before_payment(OrderStatus status, bool canCancel)
    {
        Assert.Equal(canCancel, OrderStateMachine.CanCancelByClient(status));
    }

    [Theory]
    [InlineData(OrderStatus.RejectedByStore, true)]
    [InlineData(OrderStatus.Cancelled, true)]
    [InlineData(OrderStatus.Expired, true)]
    [InlineData(OrderStatus.Delivered, false)]
    [InlineData(OrderStatus.DeliveryFailed, true)] // colis rapporté au magasin
    [InlineData(OrderStatus.Preparing, false)]
    public void Stock_is_released_only_when_the_order_will_never_be_prepared(OrderStatus status, bool releases)
    {
        Assert.Equal(releases, OrderStateMachine.ReleasesStock(status));
    }

    private static void AssertPath(OrderStatus[] path, PaymentMethod method)
    {
        for (var i = 0; i < path.Length - 1; i++)
        {
            Assert.True(OrderStateMachine.CanTransition(path[i], path[i + 1], method), $"{path[i]} → {path[i + 1]}");
        }
    }
}
