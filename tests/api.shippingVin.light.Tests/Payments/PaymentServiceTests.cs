using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Payments;
using api.shippingVin.light.Products;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Payments;

/// <summary>
/// Paiement Mobile Money sur une vraie base SQLite, avec un agrégateur simulé (bac à sable) :
/// succès, refus, délai dépassé, webhook rejoué, signature invalide, montant différent.
/// </summary>
public sealed class PaymentServiceTests : IDisposable
{
    private static readonly DateTimeOffset OpenNow = new(2026, 12, 16, 11, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"payments-{Guid.NewGuid():N}.db");
    private readonly List<IDisposable> _disposables = [];
    private readonly SqliteAppDbContext _db;
    private readonly FakeProvider _provider = new();
    private readonly RecordingNotifier _notifier = new();

    public PaymentServiceTests()
    {
        _db = NewContext();
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        foreach (var item in Enumerable.Reverse(_disposables))
        {
            item.Dispose();
        }

        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    // ---------- Lancement ----------

    [Fact]
    public async Task Pay_now_is_refused_before_the_driver_accepts()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney, driverAccepted: false);

        var error = await Assert.ThrowsAsync<ApiException>(() => Payments().InitiateAsync(order.Reference, client, Pay(), default));

        Assert.Equal("payment_not_allowed", error.Code);
        Assert.Empty(await Fresh().Payments.ToListAsync());
        Assert.Empty(_provider.Initiated);
    }

    [Fact]
    public async Task Cash_orders_are_not_paid_by_mobile_money()
    {
        var (order, client) = await OrderAsync(PaymentMethod.CashOnDelivery);

        var error = await Assert.ThrowsAsync<ApiException>(() => Payments().InitiateAsync(order.Reference, client, Pay(), default));

        Assert.Equal("payment_on_delivery", error.Code);
    }

    [Fact]
    public async Task Initiating_creates_a_pending_payment_and_asks_to_validate_on_the_phone()
    {
        var (order, client) = await OrderAsync(PaymentMethod.OrangeMoney);

        var response = await Payments().InitiateAsync(order.Reference, client, Pay("6 90 00 00 00"), default);

        Assert.Equal(PaymentStatus.AwaitingConfirmation, response.Status);
        Assert.Equal(PaymentMessages.ValidateOnPhone, response.Message);
        var payment = await Fresh().Payments.SingleAsync();
        Assert.Equal(order.Total, payment.Amount);
        Assert.Equal("+237690000000", payment.PayerPhone);
        Assert.Equal(PaymentMethod.OrangeMoney, payment.Method);
        Assert.Equal(response.Reference, payment.ProviderReference);
        Assert.Equal(PaymentMethod.OrangeMoney, Assert.Single(_provider.Initiated).Method);
        Assert.Equal(OrderStatus.AwaitingPayment, await StatusOf(order));

        var twice = await Assert.ThrowsAsync<ApiException>(() => Payments().InitiateAsync(order.Reference, client, Pay(), default));
        Assert.Equal("payment_in_progress", twice.Code); // une seule demande à la fois
    }

    // ---------- Résultats ----------

    [Fact]
    public async Task Success_webhook_marks_the_order_paid_then_preparing_and_notifies()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);

        var result = await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total), "ok", default);

        Assert.Equal(WebhookResult.Processed, result);
        var saved = await Fresh().Orders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(OrderStatus.Preparing, saved.Status);
        Assert.NotNull(saved.PaidAt);
        var paid = await Fresh().Payments.SingleAsync();
        Assert.Equal(PaymentStatus.Paid, paid.Status);
        Assert.NotNull(paid.ConfirmedAt);
        Assert.Equal(PaymentStatus.Paid, _notifier.Payments.Last().Status);
        var change = _notifier.Changes.Last(); // client, magasin et livreur
        Assert.Equal(OrderStatus.AwaitingPayment, change.Previous);
        Assert.Equal(OrderStatus.Preparing, change.Order.Status);
        Assert.NotNull(change.Order.DriverId);
    }

    [Fact]
    public async Task Refusal_keeps_the_order_awaiting_payment_so_the_client_can_retry_or_pay_on_delivery()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var first = await Payments().InitiateAsync(order.Reference, client, Pay(), default);

        await Payments().HandleWebhookAsync("fake", Webhook(first.Reference, "Failed", order.Total), "ok", default);

        Assert.Equal(OrderStatus.AwaitingPayment, await StatusOf(order));
        Assert.Equal(PaymentStatus.Failed, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Contains(PaymentMessages.RetryOrPayOnDelivery, _notifier.Payments.Last().Message);

        var retry = await Payments().InitiateAsync(order.Reference, client, Pay(), default); // nouvel essai
        Assert.NotEqual(first.Reference, retry.Reference);
        Assert.Equal(2, await Fresh().Payments.CountAsync());

        await Payments().HandleWebhookAsync("fake", Webhook(retry.Reference, "Failed", order.Total), "ok", default);
        var cash = await Orders().ChangePaymentMethodAsync(order.Reference, client, PaymentMethod.CashOnDelivery, default);
        Assert.Equal(OrderStatus.Preparing, cash.Status); // passage au paiement à la livraison
    }

    [Fact]
    public async Task Payment_not_validated_in_time_expires_through_the_safety_check()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        _provider.VerifyResult = new ProviderResult(ProviderOutcome.Pending, null, "{}", null);

        await BackdatePaymentAsync(minutes: 1);
        Assert.Equal(0, await Payments().VerifyPendingAsync(default)); // moins de 2 min : pas encore vérifié
        Assert.Empty(_provider.Verified);

        await BackdatePaymentAsync(minutes: 3);
        Assert.Equal(0, await Payments().VerifyPendingAsync(default)); // vérifié : toujours en attente
        Assert.Equal(payment.Reference, Assert.Single(_provider.Verified));

        await BackdatePaymentAsync(minutes: 11);
        Assert.Equal(1, await Payments().VerifyPendingAsync(default));

        Assert.Equal(PaymentStatus.Expired, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Equal(OrderStatus.AwaitingPayment, await StatusOf(order));
    }

    [Fact]
    public async Task Safety_check_applies_a_success_the_webhook_never_delivered()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        _provider.VerifyResult = new ProviderResult(ProviderOutcome.Succeeded, order.Total, "{}", null);
        await BackdatePaymentAsync(minutes: 3);

        Assert.Equal(1, await Payments().VerifyPendingAsync(default));

        Assert.Equal(OrderStatus.Preparing, await StatusOf(order));
    }

    [Fact]
    public async Task Replayed_webhook_has_a_single_effect()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        var body = Webhook(payment.Reference, "Succeeded", order.Total);

        Assert.Equal(WebhookResult.Processed, await Payments().HandleWebhookAsync("fake", body, "ok", default));
        var paidAt = (await Fresh().Orders.SingleAsync(o => o.Id == order.Id)).PaidAt;
        var notifications = _notifier.Payments.Count;

        Assert.Equal(WebhookResult.AlreadyProcessed, await Payments().HandleWebhookAsync("fake", body, "ok", default));
        Assert.Equal(WebhookResult.AlreadyProcessed,
            await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Failed", order.Total), "ok", default));

        var saved = await Fresh().Orders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal(OrderStatus.Preparing, saved.Status);
        Assert.Equal(paidAt, saved.PaidAt);
        Assert.Equal(PaymentStatus.Paid, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Equal(notifications, _notifier.Payments.Count); // personne n'est prévenu deux fois
    }

    [Fact]
    public async Task Webhook_with_a_bad_signature_is_rejected_and_has_no_effect()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        var body = Webhook(payment.Reference, "Succeeded", order.Total);

        Assert.Equal(WebhookResult.Rejected, await Payments().HandleWebhookAsync("fake", body, "falsifiée", default));
        Assert.Equal(WebhookResult.Rejected, await Payments().HandleWebhookAsync("fake", body, null, default));
        Assert.Equal(WebhookResult.Rejected, await Payments().HandleWebhookAsync("autre", body, "ok", default));

        Assert.Equal(OrderStatus.AwaitingPayment, await StatusOf(order));
        Assert.Equal(PaymentStatus.AwaitingConfirmation, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Empty(_notifier.Payments);
    }

    [Fact]
    public async Task Amount_different_from_the_total_blocks_the_order_and_alerts_the_admin()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);

        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total - 1_000), "ok", default);

        Assert.Equal(OrderStatus.PaymentReview, await StatusOf(order));
        var alert = Assert.Single(_notifier.Alerts);
        Assert.Equal(order.Total, alert.ExpectedAmount);
        Assert.Equal(order.Total - 1_000, alert.ReceivedAmount);
        Assert.Null((await Fresh().Orders.SingleAsync(o => o.Id == order.Id)).PaidAt);

        // Bloquée : ni expiration automatique, ni annulation par le client.
        Assert.Equal(0, await Orders(OpenNow.AddDays(1)).ExpireDueAsync(default));
        var cancel = await Assert.ThrowsAsync<ApiException>(() => Orders().CancelByClientAsync(order.Reference, client, null, default));
        Assert.Equal("invalid_transition", cancel.Code);
    }

    [Fact]
    public async Task Payment_received_after_the_order_was_cancelled_is_marked_to_refund()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        await Fresh().Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));

        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total), "ok", default);

        Assert.Equal(PaymentStatus.RefundPending, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Single(_notifier.Alerts);
    }

    [Fact]
    public async Task An_order_whose_payment_is_being_validated_does_not_expire_and_cannot_switch_method()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        await Payments().InitiateAsync(order.Reference, client, Pay(), default);

        Assert.Equal(0, await Orders(OpenNow.AddMinutes(30)).ExpireDueAsync(default));
        var change = await Assert.ThrowsAsync<ApiException>(() =>
            Orders().ChangePaymentMethodAsync(order.Reference, client, PaymentMethod.CashOnDelivery, default));
        Assert.Equal("payment_in_progress", change.Code);
    }

    // ---------- Reçu ----------

    [Fact]
    public async Task Receipt_amounts_match_the_order_and_carry_the_transaction_reference()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total), "ok", default);

        var receipt = await OrderReceipts.LoadAsync(Fresh(), order.Reference, new ReceiptViewer(client, false, false, true), default);

        var saved = await Fresh().Orders.Include(o => o.Lines).SingleAsync(o => o.Id == order.Id);
        Assert.Equal(saved.Reference, receipt.Reference);
        Assert.Equal(saved.Subtotal, receipt.Subtotal);
        Assert.Equal(saved.DeliveryFee, receipt.DeliveryFee);
        Assert.Equal(saved.Total, receipt.Total);
        Assert.Equal(receipt.Subtotal + receipt.DeliveryFee, receipt.Total);
        Assert.Equal(saved.Lines.Sum(l => l.LineTotal), receipt.Lines.Sum(l => l.LineTotal));
        Assert.Equal("Cave test", receipt.StoreName);
        Assert.Equal(PaymentMethod.MtnMobileMoney, receipt.PaymentMethod);
        Assert.Equal(saved.PaidAt, receipt.PaidAt);
        Assert.Equal(payment.Reference, receipt.TransactionReference);
    }

    [Fact]
    public async Task Receipt_is_visible_to_the_client_the_store_of_the_order_and_admins_only()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total), "ok", default);
        var storeOwner = await Fresh().Stores.Where(s => s.Id == order.StoreId).Select(s => s.OwnerId).SingleAsync();
        var (other, otherClient) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var otherStoreOwner = await Fresh().Stores.Where(s => s.Id == other.StoreId).Select(s => s.OwnerId).SingleAsync();

        Assert.NotNull(await OrderReceipts.LoadAsync(Fresh(), order.Reference, new ReceiptViewer(storeOwner, false, true, false), default));
        Assert.NotNull(await OrderReceipts.LoadAsync(Fresh(), order.Reference, new ReceiptViewer(Guid.NewGuid(), true, false, false), default));

        foreach (var stranger in new[]
        {
            new ReceiptViewer(otherClient, false, false, true), // un autre client
            new ReceiptViewer(otherStoreOwner, false, true, false), // un autre magasin
            new ReceiptViewer(storeOwner, false, false, true), // le gérant, mais sans le rôle magasin
        })
        {
            var error = await Assert.ThrowsAsync<ApiException>(() => OrderReceipts.LoadAsync(Fresh(), order.Reference, stranger, default));
            Assert.Equal(404, error.StatusCode);
        }
    }

    [Fact]
    public async Task Receipt_is_not_available_before_payment()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            OrderReceipts.LoadAsync(Fresh(), order.Reference, new ReceiptViewer(client, false, false, true), default));

        Assert.Equal("receipt_not_available", error.Code);
    }

    [Fact]
    public async Task Cash_order_receipt_is_available_once_delivered_without_transaction_reference()
    {
        var (order, client) = await OrderAsync(PaymentMethod.CashOnDelivery); // livreur accepté : en préparation
        foreach (var step in new[] { OrderStatus.InDelivery, OrderStatus.Delivered })
        {
            await Orders().TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        var receipt = await OrderReceipts.LoadAsync(Fresh(), order.Reference, new ReceiptViewer(client, false, false, true), default);

        Assert.Equal(PaymentMethod.CashOnDelivery, receipt.PaymentMethod);
        Assert.Null(receipt.TransactionReference);
        Assert.Equal(order.Total, receipt.Total);
    }

    // ---------- Mes commandes ----------

    [Fact]
    public async Task My_orders_show_the_store_reason_and_the_refund()
    {
        var (refunded, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(refunded.Reference, client, Pay(), default);
        await Fresh().Orders.Where(o => o.Id == refunded.Id).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.Status, OrderStatus.RejectedByStore)
            .SetProperty(o => o.RejectionReason, "Un produit est en rupture de stock."));
        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", refunded.Total), "ok", default); // payée après coup

        var (items, total) = await OrderQueries.MineAsync(Fresh(), client, 1, 20, default);

        Assert.Equal(1, total);
        var item = Assert.Single(items);
        Assert.Equal(OrderStatus.RejectedByStore, item.Status);
        Assert.Equal("Un produit est en rupture de stock.", item.RejectionReason);
        Assert.Equal(PaymentMethod.MtnMobileMoney, item.PaymentMethod);
        Assert.Equal(PaymentStatus.RefundPending, item.Refund);
        Assert.Equal("Cave test", item.StoreName);
        Assert.Equal(2, item.ItemCount);
        Assert.Equal(refunded.Total, item.Total);
    }

    [Fact]
    public async Task My_orders_list_only_the_clients_orders_newest_first_without_refund_by_default()
    {
        var (first, client) = await OrderAsync(PaymentMethod.CashOnDelivery);
        var (_, otherClient) = await OrderAsync(PaymentMethod.CashOnDelivery);

        var (items, total) = await OrderQueries.MineAsync(Fresh(), client, 1, 20, default);

        Assert.Equal(1, total);
        Assert.Equal(first.Reference, Assert.Single(items).Reference);
        Assert.Null(items[0].Refund);
        Assert.Null(items[0].RejectionReason);
        Assert.NotEqual(client, otherClient);
    }

    // ---------- Page A4 : commandes et paiements ----------

    [Fact]
    public async Task Admin_marks_a_payment_refunded_and_the_order_leaves_to_refund()
    {
        var (order, client) = await OrderAsync(PaymentMethod.MtnMobileMoney);
        var payment = await Payments().InitiateAsync(order.Reference, client, Pay(), default);
        await Fresh().Orders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.Status, OrderStatus.Cancelled));
        await Payments().HandleWebhookAsync("fake", Webhook(payment.Reference, "Succeeded", order.Total), "ok", default); // payée trop tard
        var admin = await AdminIdAsync();

        var before = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.ToRefund, null, null, null, 1, 20, default);
        Assert.Equal(1, before.Counts.ToRefund);
        var row = Assert.Single(before.Page.Items);
        Assert.Equal(PaymentStatus.RefundPending, row.PaymentStatus);

        var paymentId = (await Fresh().Payments.SingleAsync()).Id;
        _notifier.Clear();
        await Payments().MarkRefundedAsync(paymentId, admin, default);

        var refunded = await Fresh().Payments.SingleAsync();
        Assert.Equal(PaymentStatus.Refunded, refunded.Status);
        Assert.NotNull(refunded.RefundedAt);
        Assert.Equal(admin, refunded.RefundedById);
        Assert.Equal(PaymentStatus.Refunded, Assert.Single(_notifier.Payments).Status); // client prévenu
        var after = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.ToRefund, null, null, null, 1, 20, default);
        Assert.Equal(0, after.Counts.ToRefund);
        Assert.Empty(after.Page.Items);

        var detail = await AdminOrderQueries.DetailAsync(Fresh(), order.Reference, default);
        Assert.Equal("Admin Test", Assert.Single(detail.Payments).RefundedByName);
        Assert.Equal(PaymentStatus.Refunded, detail.Order.PaymentStatus);

        var twice = await Assert.ThrowsAsync<ApiException>(() => Payments().MarkRefundedAsync(paymentId, admin, default));
        Assert.Equal("refund_not_pending", twice.Code);
    }

    [Fact]
    public async Task Admin_orders_are_filtered_by_chip_payment_method_and_search()
    {
        var (momo, _) = await OrderAsync(PaymentMethod.MtnMobileMoney); // en attente de paiement
        var (cash, _) = await OrderAsync(PaymentMethod.CashOnDelivery); // en préparation
        var (refused, _) = await OrderAsync(PaymentMethod.CashOnDelivery, driverAccepted: false);
        await Fresh().Orders.Where(o => o.Id == refused.Id).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.Status, OrderStatus.RejectedByStore).SetProperty(o => o.RejectionReason, "Un produit est en rupture de stock."));

        var inProgress = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.InProgress, null, null, null, 1, 20, default);
        Assert.Equal(new AdminOrderCounts(2, 0, 1, 0), inProgress.Counts);
        Assert.Equal([cash.Reference, momo.Reference], inProgress.Page.Items.Select(i => i.Reference)); // plus récente d'abord
        Assert.Equal("Livreur", inProgress.Page.Items[0].DriverName);
        Assert.Equal("Douala", inProgress.Page.Items[0].CityName);

        var stopped = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.Stopped, null, null, null, 1, 20, default);
        Assert.Equal(refused.Reference, Assert.Single(stopped.Page.Items).Reference);
        Assert.Equal("Un produit est en rupture de stock.", (await AdminOrderQueries.DetailAsync(Fresh(), refused.Reference, default)).RejectionReason);

        var cashOnly = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.InProgress, null, PaymentMethod.CashOnDelivery, null, 1, 20, default);
        Assert.Equal(cash.Reference, Assert.Single(cashOnly.Page.Items).Reference);

        var byReference = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.InProgress, null, null, momo.Reference, 1, 20, default);
        Assert.Equal(momo.Reference, Assert.Single(byReference.Page.Items).Reference);
        var byClient = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.InProgress, null, null, "client", 1, 20, default);
        Assert.Equal(2, byClient.Page.Items.Count);
        var nobody = await AdminOrderQueries.ListAsync(Fresh(), AdminOrderFilter.InProgress, null, null, "personne", 1, 20, default);
        Assert.Empty(nobody.Page.Items);
    }

    private async Task<Guid> AdminIdAsync()
    {
        await using var db = Fresh();
        var admin = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Admin Test" };
        db.Users.Add(admin);
        await db.SaveChangesAsync();
        return admin.Id;
    }

    // ---------- Notch Pay ----------

    [Fact]
    public void Notch_pay_signature_is_an_hmac_sha256_of_the_raw_body()
    {
        var provider = NotchPay(new StubHandler(), webhookHash: "hsk_test_secret");
        var body = Encoding.UTF8.GetBytes("""{"type":"payment.complete","data":{"reference":"BX-1-x","status":"complete","amount":5000}}""");
        var good = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes("hsk_test_secret"), body));

        Assert.True(provider.VerifyWebhookSignature(body, good));
        Assert.True(provider.VerifyWebhookSignature(body, good.ToUpperInvariant()));
        Assert.False(provider.VerifyWebhookSignature(body, good[..^2] + "00"));
        Assert.False(provider.VerifyWebhookSignature(body, "pas-hexa"));
        Assert.False(provider.VerifyWebhookSignature(body, null));
        Assert.False(NotchPay(new StubHandler(), webhookHash: "").VerifyWebhookSignature(body, good)); // clé absente : tout est refusé

        var notification = provider.ParseWebhook(body)!;
        Assert.Equal("BX-1-x", notification.ProviderReference);
        Assert.Equal(ProviderOutcome.Succeeded, notification.Result.Outcome);
        Assert.Equal(5000, notification.Result.Amount);
    }

    [Theory]
    [InlineData("complete", ProviderOutcome.Succeeded)]
    [InlineData("failed", ProviderOutcome.Failed)]
    [InlineData("canceled", ProviderOutcome.Failed)]
    [InlineData("expired", ProviderOutcome.Expired)]
    [InlineData("pending", ProviderOutcome.Pending)]
    [InlineData("processing", ProviderOutcome.Pending)]
    public void Notch_pay_statuses_are_mapped(string status, ProviderOutcome expected) =>
        Assert.Equal(expected, NotchPayProvider.ResultOf(JsonNode.Parse($$"""{"status":"{{status}}","amount":5000}""")!, "{}").Outcome);

    [Fact]
    public async Task Notch_pay_creates_the_payment_then_asks_the_phone_with_the_operator_channel()
    {
        var handler = new StubHandler(
            (HttpStatusCode.Created, """{"transaction":{"reference":"BX-1-x","status":"pending","amount":5000}}"""),
            (HttpStatusCode.Accepted, """{"transaction":{"reference":"BX-1-x","status":"processing"}}"""));
        var provider = NotchPay(handler);

        var result = await provider.InitiateAsync(new PaymentInitiation("BX-1-x", 5000, PaymentMethod.OrangeMoney, "+237690000000", "Commande BX-1"), default);

        Assert.Equal(ProviderOutcome.Pending, result.Outcome);
        Assert.Equal(["POST /payments", "POST /payments/BX-1-x"], handler.Requests.Select(r => r.Line));
        Assert.All(handler.Requests, r => Assert.Equal("pk_test_public", r.Authorization));
        Assert.Contains("\"cm.orange\"", handler.Requests[1].Body);
        Assert.Contains("237690000000", handler.Requests[1].Body);
    }

    [Fact]
    public async Task Notch_pay_refusal_and_missing_keys_fail_without_charging()
    {
        var refused = await NotchPay(new StubHandler((HttpStatusCode.UnprocessableEntity, """{"message":"Invalid phone"}""")))
            .InitiateAsync(new PaymentInitiation("BX-1-y", 5000, PaymentMethod.MtnMobileMoney, "+237670000002", "x"), default);
        Assert.Equal(ProviderOutcome.Failed, refused.Outcome);
        Assert.Contains("Invalid phone", refused.ErrorMessage);

        var handler = new StubHandler();
        var unconfigured = await NotchPay(handler, publicKey: "")
            .InitiateAsync(new PaymentInitiation("BX-1-z", 5000, PaymentMethod.MtnMobileMoney, "+237670000000", "x"), default);
        Assert.Equal(ProviderOutcome.Failed, unconfigured.Outcome);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public void Aggregator_responses_are_logged_without_personal_data()
    {
        var clean = PaymentLogSanitizer.Sanitize("""{"transaction":{"reference":"BX-1-x","status":"complete","customer":{"phone":"+237670000000","email":"a@b.c","name":"Jean"}},"phone":"+237670000000"}""");

        Assert.DoesNotContain("670000000", clean);
        Assert.DoesNotContain("a@b.c", clean);
        Assert.DoesNotContain("Jean", clean);
        Assert.Contains("BX-1-x", clean);
        Assert.Contains("complete", clean);
    }

    // ---------- Outils ----------

    private static InitiatePaymentRequest Pay(string phone = "670000000") => new(phone);

    private static byte[] Webhook(string reference, string outcome, decimal amount) =>
        JsonSerializer.SerializeToUtf8Bytes(new { reference, outcome, amount });

    private static NotchPayProvider NotchPay(StubHandler handler, string publicKey = "pk_test_public", string webhookHash = "hsk_test_secret") =>
        new(new HttpClient(handler), Options.Create(new NotchPayOptions { PublicKey = publicKey, WebhookHash = webhookHash }),
            NullLogger<NotchPayProvider>.Instance);

    private Task<OrderStatus> StatusOf(Order order) =>
        Fresh().Orders.Where(o => o.Id == order.Id).Select(o => o.Status).SingleAsync();

    private Task BackdatePaymentAsync(int minutes)
    {
        var at = DateTime.UtcNow.AddMinutes(-minutes); // CreatedAt est horodaté par la base (horloge réelle)
        return Fresh().Payments.ExecuteUpdateAsync(s => s.SetProperty(p => p.CreatedAt, at));
    }

    /// <summary>Commande prête à payer : magasin et livreur d'accord (sauf <paramref name="driverAccepted"/> = false).</summary>
    private async Task<(Order Order, Guid ClientId)> OrderAsync(PaymentMethod method, bool driverAccepted = true)
    {
        var client = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Client", CityId = CityConfiguration.DoualaId };
        var driver = new api.shippingVin.light.Drivers.Driver
        {
            User = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Livreur" },
            CityId = CityConfiguration.DoualaId, Vehicle = VehicleType.Motorbike, Status = DriverStatus.Active, IsAvailable = true,
        };
        var store = new Store
        {
            Owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" },
            Name = "Cave test",
            PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999),
            Address = "Akwa, Douala",
            CityId = CityConfiguration.DoualaId,
            Status = StoreStatus.Active,
            IsAcceptingOrders = true,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        _db.AddRange(client, driver, store);
        await _db.SaveChangesAsync();
        var product = new Product
        {
            StoreId = store.Id, CategoryId = await _db.Categories.Select(c => c.Id).FirstAsync(),
            Name = "Rosé d'Anjou", Price = 8_000, Stock = 10, IsActive = true,
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();

        var order = await Orders().CreateAsync(client.Id, new CreateOrderRequest(store.Id, [new OrderLineRequest(product.Id, 2)], method,
            new DeliveryAddressRequest(4.0511, 9.7679, "Face pharmacie", "690000099")), default);
        await Orders().AcceptByStoreAsync(order.Reference, store.Id, default);
        if (driverAccepted)
        {
            order = await Orders().AcceptByDriverAsync(order.Reference, driver.Id, default);
        }

        _notifier.Clear();
        return (order, client.Id);
    }

    private SqliteAppDbContext NewContext()
    {
        var connection = new SqliteConnection($"Data Source={_path};Default Timeout=30");
        connection.Open();
        SqliteFunctionsInterceptor.Register(connection);
        var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(connection).UseSnakeCaseNamingConvention().Options);
        _disposables.Add(connection);
        _disposables.Add(context);
        return context;
    }

    private SqliteAppDbContext Fresh() => NewContext();

    private OrderService Orders(DateTimeOffset? now = null)
    {
        var db = NewContext();
        return new OrderService(db, new SettingsService(db, new MemoryCache(new MemoryCacheOptions())), new FixedTime(now ?? OpenNow),
            Options.Create(new PhoneOptions()), _notifier, NullLogger<OrderService>.Instance);
    }

    /// <summary>Horloge réelle : CreatedAt des paiements est horodaté par la base.</summary>
    private PaymentService Payments() =>
        new(NewContext(), _provider, _notifier, TimeProvider.System, Options.Create(new PhoneOptions()), NullLogger<PaymentService>.Instance);

    /// <summary>Agrégateur simulé (bac à sable) : signature « ok » valide ; corps {reference, outcome, amount}.</summary>
    private sealed class FakeProvider : IPaymentProvider
    {
        public List<PaymentInitiation> Initiated { get; } = [];
        public List<string> Verified { get; } = [];
        public ProviderResult InitiateResult { get; set; } = new(ProviderOutcome.Pending, null, "{}", null);
        public ProviderResult VerifyResult { get; set; } = new(ProviderOutcome.Pending, null, "{}", null);

        public string Name => "fake";
        public string SignatureHeader => "X-Signature";

        public Task<ProviderResult> InitiateAsync(PaymentInitiation payment, CancellationToken cancellationToken)
        {
            Initiated.Add(payment);
            return Task.FromResult(InitiateResult);
        }

        public Task<ProviderResult> VerifyAsync(string providerReference, CancellationToken cancellationToken)
        {
            Verified.Add(providerReference);
            return Task.FromResult(VerifyResult);
        }

        public bool VerifyWebhookSignature(ReadOnlySpan<byte> body, string? signature) => signature == "ok";

        public ProviderNotification? ParseWebhook(ReadOnlySpan<byte> body)
        {
            var json = JsonNode.Parse(body)!;
            var outcome = Enum.Parse<ProviderOutcome>(json["outcome"]!.GetValue<string>());
            return new ProviderNotification(json["reference"]!.GetValue<string>(),
                new ProviderResult(outcome, json["amount"]!.GetValue<decimal>(), json.ToJsonString(), outcome == ProviderOutcome.Failed ? "Solde insuffisant." : null));
        }
    }

    private sealed class RecordingNotifier : IOrderNotifier
    {
        public List<OrderChange> Changes { get; } = [];
        public List<PaymentStatusChangedEvent> Payments { get; } = [];
        public List<PaymentAlertEvent> Alerts { get; } = [];

        public void Clear()
        {
            Changes.Clear();
            Payments.Clear();
            Alerts.Clear();
        }

        public Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
        {
            Changes.Add(change);
            return Task.CompletedTask;
        }

        public Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken)
        {
            Payments.Add(payment);
            return Task.CompletedTask;
        }

        public Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken)
        {
            Alerts.Add(alert);
            return Task.CompletedTask;
        }
    }

    private sealed class StubHandler(params (HttpStatusCode Status, string Body)[] responses) : HttpMessageHandler
    {
        private int _next;

        public List<(string Line, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(($"{request.Method} {request.RequestUri!.AbsolutePath}", request.Headers.TryGetValues("Authorization", out var auth) ? auth.Single() : null, body));
            var (status, json) = responses[Math.Min(_next++, responses.Length - 1)];
            return new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
