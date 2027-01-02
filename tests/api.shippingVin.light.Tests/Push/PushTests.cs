using System.Diagnostics;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Devices;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Push;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Stores;
using api.shippingVin.light.Validation;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using shared.shippingVin.light.Contracts.Devices;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Push;

/// <summary>
/// Notifications push (SHIP-64) : qui est prévenu de quoi, textes sans donnée sensible, envoi à tous les appareils en tâche
/// de fond, jetons invalides supprimés, appareils enregistrés et retirés. Firebase est remplacé par un faux expéditeur.
/// </summary>
public sealed class PushTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 18, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection;
    private readonly ServiceProvider _services;
    private readonly FakeSender _sender = new();

    public PushTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        SqliteFunctionsInterceptor.Register(_connection);
        var options = new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(_connection).UseSnakeCaseNamingConvention().Options;

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<AppDbContext>(_ => new SqliteAppDbContext(options));
        services.AddSingleton<TimeProvider>(new FixedTime(Now));
        services.AddScoped<DeviceService>();
        _services = services.BuildServiceProvider();

        using var scope = _services.CreateScope();
        scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.Migrate();
    }

    public void Dispose()
    {
        _services.Dispose();
        _connection.Dispose();
    }

    // ---------- Qui est prévenu de quoi ----------

    [Fact]
    public void A_new_order_notifies_the_store()
    {
        var change = Change(OrderStatus.Placed, previous: null);

        var push = Assert.Single(OrderPushes.For(change));

        Assert.Equal((null, change.StoreId), (push.UserId, push.StoreId));
        Assert.Equal(("Nouvelle commande", "Commande BX-1042 à accepter."), (push.Message.Title, push.Message.Body));
        Assert.Equal(PushData.StoreOrder, push.Message.Data[PushData.Type]);
        Assert.Equal("BX-1042", push.Message.Data[PushData.Reference]);
        Assert.Equal(change.Order.Id.ToString(), push.Message.Data[PushData.OrderId]);
    }

    [Fact]
    public void An_accepted_order_tells_the_client_and_offers_the_mission_to_the_drivers_of_the_city()
    {
        var (paul, jean) = (Guid.NewGuid(), Guid.NewGuid());
        var change = Change(OrderStatus.AcceptedByStore, OrderStatus.Placed, drivers: [paul, jean]);

        var pushes = OrderPushes.For(change);

        Assert.Contains(pushes, p => p.UserId == change.Order.ClientId && p.Message.Title == "Commande acceptée");
        Assert.Equal([paul, jean], pushes.Where(p => p.Message.Title == "Nouvelle mission").Select(p => p.UserId!.Value));
        Assert.All(pushes.Where(p => p.Message.Title == "Nouvelle mission"), p => Assert.Equal(PushData.Mission, p.Message.Data[PushData.Type]));
    }

    [Theory]
    [InlineData(OrderStatus.AwaitingPayment, OrderStatus.AcceptedByStore, "Payez maintenant")]
    [InlineData(OrderStatus.Preparing, OrderStatus.AcceptedByStore, "Livreur trouvé")] // paiement à la livraison
    [InlineData(OrderStatus.Paid, OrderStatus.AwaitingPayment, "Paiement confirmé")]
    [InlineData(OrderStatus.InDelivery, OrderStatus.ReadyForPickup, "Commande en route")]
    [InlineData(OrderStatus.Delivered, OrderStatus.InDelivery, "Commande livrée")]
    [InlineData(OrderStatus.RejectedByStore, OrderStatus.Placed, "Commande refusée")]
    [InlineData(OrderStatus.Expired, OrderStatus.Placed, "Commande expirée")]
    public void The_client_is_told_each_step(OrderStatus status, OrderStatus previous, string title)
    {
        var change = Change(status, previous);

        var client = Assert.Single(OrderPushes.For(change), p => p.UserId == change.Order.ClientId);

        Assert.Equal(title, client.Message.Title);
        Assert.Equal(PushData.ClientOrder, client.Message.Data[PushData.Type]);
    }

    [Fact]
    public void A_confirmed_mobile_money_payment_tells_the_client_and_the_store_it_can_prepare()
    {
        // Ce que fait vraiment le paiement : « en attente du paiement » → « en préparation » directement, payée.
        var change = Change(OrderStatus.Preparing, OrderStatus.AwaitingPayment, paidAt: Now.UtcDateTime);

        var pushes = OrderPushes.For(change);

        var store = Assert.Single(pushes, p => p.StoreId == change.StoreId);
        Assert.Equal(("Paiement reçu", "La commande BX-1042 est payée : vous pouvez la préparer."), (store.Message.Title, store.Message.Body));
        Assert.Equal("Paiement confirmé", Assert.Single(pushes, p => p.UserId == change.Order.ClientId).Message.Title);
    }

    [Fact]
    public void Switching_to_cash_while_awaiting_payment_does_not_claim_a_payment()
    {
        var change = Change(OrderStatus.Preparing, OrderStatus.AwaitingPayment, method: PaymentMethod.CashOnDelivery);

        Assert.DoesNotContain(OrderPushes.For(change), p => p.Message.Title is "Paiement confirmé" or "Paiement reçu");
    }

    [Theory]
    [InlineData(false, "Votre commande BX-1042 n'a pas pu être livrée.")]
    [InlineData(true, "Votre commande BX-1042 n'a pas pu être livrée. Votre paiement vous sera remboursé.")]
    public void A_failed_delivery_tells_the_client_and_the_store(bool refund, string clientText)
    {
        var change = Change(OrderStatus.DeliveryFailed, OrderStatus.InDelivery, refundPending: refund);

        var pushes = OrderPushes.For(change);

        var client = Assert.Single(pushes, p => p.UserId == change.Order.ClientId);
        Assert.Equal(("Livraison impossible", clientText), (client.Message.Title, client.Message.Body));
        var store = Assert.Single(pushes, p => p.StoreId == change.StoreId);
        Assert.Equal("Livraison échouée", store.Message.Title);
    }

    [Fact]
    public void An_abandoned_mission_tells_the_client_and_the_store_and_is_offered_again_to_the_drivers()
    {
        var jean = Guid.NewGuid();
        var change = Change(OrderStatus.ReadyForPickup, OrderStatus.ReadyForPickup, drivers: [jean], kind: OrderChangeKind.DriverAbandoned);

        var pushes = OrderPushes.For(change);

        Assert.Equal("Changement de livreur", Assert.Single(pushes, p => p.UserId == change.Order.ClientId).Message.Title);
        Assert.Equal("Livreur remplacé", Assert.Single(pushes, p => p.StoreId == change.StoreId).Message.Title);
        Assert.Equal("Nouvelle mission", Assert.Single(pushes, p => p.UserId == jean).Message.Title);
    }

    [Fact]
    public void A_mission_taken_over_tells_the_client()
    {
        var change = Change(OrderStatus.Preparing, OrderStatus.Preparing, kind: OrderChangeKind.DriverReplaced);

        var push = Assert.Single(OrderPushes.For(change));

        Assert.Equal((change.Order.ClientId, "Nouveau livreur"), (push.UserId!.Value, push.Message.Title));
    }

    [Fact]
    public async Task A_refund_marked_done_tells_the_client()
    {
        var push = new QueuedPush();
        var notifier = new PushOrderNotifier(push, NullLogger<PushOrderNotifier>.Instance);
        var client = Guid.NewGuid();

        await notifier.NotifyPaymentAsync(client, new PaymentStatusChangedEvent("BX-1042", PaymentStatus.Refunded, "Remboursé", Now.UtcDateTime), default);
        await notifier.NotifyPaymentAsync(client, new PaymentStatusChangedEvent("BX-1043", PaymentStatus.Failed, "Refusé", Now.UtcDateTime), default);

        var sent = Assert.Single(push.Requests); // les autres résultats de paiement suivent la commande
        Assert.Equal((client, "Remboursement effectué"), (sent.UserId!.Value, sent.Message.Title));
        Assert.Equal(PushData.ClientOrder, sent.Message.Data[PushData.Type]);
        Assert.Equal("BX-1042", sent.Message.Data[PushData.Reference]);
    }

    [Fact]
    public void Preparing_after_the_payment_sends_nothing_new()
    {
        Assert.Empty(OrderPushes.For(Change(OrderStatus.Preparing, OrderStatus.Paid)));
    }

    [Fact]
    public void Texts_never_contain_the_client_address_phone_name_or_amount()
    {
        var statuses = new (OrderStatus Status, OrderStatus? Previous)[]
        {
            (OrderStatus.Placed, null), (OrderStatus.AcceptedByStore, OrderStatus.Placed), (OrderStatus.AwaitingPayment, OrderStatus.AcceptedByStore),
            (OrderStatus.Preparing, OrderStatus.AcceptedByStore), (OrderStatus.Paid, OrderStatus.AwaitingPayment),
            (OrderStatus.InDelivery, OrderStatus.ReadyForPickup), (OrderStatus.Delivered, OrderStatus.InDelivery),
            (OrderStatus.RejectedByStore, OrderStatus.Placed), (OrderStatus.Expired, OrderStatus.Placed),
        };

        foreach (var (status, previous) in statuses)
        {
            foreach (var push in OrderPushes.For(Change(status, previous, drivers: [Guid.NewGuid()])))
            {
                var text = push.Message.Title + " " + push.Message.Body + " " + string.Join(" ", push.Message.Data.Values);
                Assert.DoesNotContain("Aïcha", text);
                Assert.DoesNotContain("Rue des Cocotiers", text);
                Assert.DoesNotContain("690000042", text);
                Assert.DoesNotContain("25 500", text);
                Assert.DoesNotContain("25500", text);
            }
        }
    }

    [Theory]
    [InlineData(StoreDecision.Approved, "Magasin validé")]
    [InlineData(StoreDecision.Rejected, "Demande non retenue")]
    public void Store_owner_is_told_when_the_store_is_validated_or_refused_without_the_reason(StoreDecision decision, string title)
    {
        var message = AccountPushes.ForStore(decision)!;

        Assert.Equal(title, message.Title);
        Assert.Equal(PushData.Account, message.Data[PushData.Type]);
        Assert.Null(AccountPushes.ForStore(StoreDecision.Suspended));
    }

    // ---------- Envoi ----------

    [Fact]
    public async Task A_push_goes_to_every_device_of_the_user_and_invalid_tokens_are_removed()
    {
        var user = await UserAsync();
        await RegisterAsync(user, "jeton-telephone");
        await RegisterAsync(user, "jeton-tablette");
        _sender.Invalid.Add("jeton-tablette"); // application désinstallée : Firebase refuse ce jeton

        await Dispatcher().DeliverAsync(PushRequest.ToUser(user, Message("Commande en route")), default);

        var sent = Assert.Single(_sender.Sent);
        Assert.Equal(["jeton-telephone", "jeton-tablette"], sent.Tokens.Order(StringComparer.Ordinal).Reverse());
        Assert.Equal(["jeton-telephone"], await TokensAsync(user));
    }

    [Fact]
    public async Task A_store_push_goes_to_the_devices_of_its_owner()
    {
        var owner = await UserAsync();
        var storeId = await StoreAsync(owner);
        await RegisterAsync(owner, "jeton-gerant");

        await Dispatcher().DeliverAsync(PushRequest.ToStore(storeId, Message("Nouvelle commande")), default);

        Assert.Equal(["jeton-gerant"], Assert.Single(_sender.Sent).Tokens);
    }

    [Fact]
    public async Task Nothing_is_sent_to_a_user_without_device()
    {
        await Dispatcher().DeliverAsync(PushRequest.ToUser(await UserAsync(), Message("Commande livrée")), default);

        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public async Task Sending_is_done_in_the_background_within_ten_seconds()
    {
        // La requête HTTP met la notification en file et repart aussitôt ; la tâche de fond l'envoie.
        var owner = await UserAsync();
        var storeId = await StoreAsync(owner);
        await RegisterAsync(owner, "jeton-magasin");
        var queue = new PushQueue();
        using var dispatcher = new PushDispatcher(queue, _services.GetRequiredService<IServiceScopeFactory>(), _sender, NullLogger<PushDispatcher>.Instance);
        await dispatcher.StartAsync(default);

        var clock = Stopwatch.StartNew();
        var enqueue = new PushService(queue).SendToStoreAsync(storeId, "Nouvelle commande", "Commande BX-1042 à accepter.");
        Assert.True(enqueue.IsCompleted); // ne bloque pas la requête
        var sent = await _sender.FirstSend.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal(["jeton-magasin"], sent.Tokens);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10));
        await dispatcher.StopAsync(default);
    }

    [Fact]
    public async Task A_failing_push_does_not_stop_the_next_ones()
    {
        var user = await UserAsync();
        await RegisterAsync(user, "jeton");
        var queue = new PushQueue();
        var sender = new FakeSender { FailFirst = true };
        using var dispatcher = new PushDispatcher(queue, _services.GetRequiredService<IServiceScopeFactory>(), sender, NullLogger<PushDispatcher>.Instance);
        await dispatcher.StartAsync(default);

        await queue.WriteAsync(PushRequest.ToUser(user, Message("Panne Firebase")));
        await queue.WriteAsync(PushRequest.ToUser(user, Message("Commande livrée")));
        var sent = await sender.FirstSend.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.Equal("Commande livrée", sent.Message.Title);
        await dispatcher.StopAsync(default);
    }

    // ---------- Appareils ----------

    [Fact]
    public async Task The_same_token_is_one_device_that_follows_the_last_signed_in_account()
    {
        var (first, second) = (await UserAsync(), await UserAsync());
        await RegisterAsync(first, "jeton-partage");
        await RegisterAsync(first, "jeton-partage"); // reconnexion : mise à jour, pas de doublon
        await RegisterAsync(second, "jeton-partage"); // téléphone prêté : rattaché au nouveau compte

        Assert.Empty(await TokensAsync(first));
        Assert.Equal(["jeton-partage"], await TokensAsync(second));
    }

    [Fact]
    public async Task Signing_out_removes_only_this_device_of_this_account()
    {
        var (me, other) = (await UserAsync(), await UserAsync());
        await RegisterAsync(me, "mon-telephone");
        await RegisterAsync(me, "ma-tablette");
        await RegisterAsync(other, "son-telephone");

        using (var scope = _services.CreateScope())
        {
            var devices = scope.ServiceProvider.GetRequiredService<DeviceService>();
            await devices.UnregisterAsync(me, "mon-telephone", default);
            await devices.UnregisterAsync(me, "son-telephone", default); // pas le sien : sans effet
        }

        Assert.Equal(["ma-tablette"], await TokensAsync(me));
        Assert.Equal(["son-telephone"], await TokensAsync(other));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("jeton", true)]
    public void A_device_needs_a_token(string token, bool valid) =>
        Assert.Equal(valid, new RegisterDeviceRequestValidator().Validate(new RegisterDeviceRequest(token, DevicePlatform.Android, "1.0")).IsValid);

    // ---------- Outils ----------

    private static PushMessage Message(string title) => new(title, "Texte", new Dictionary<string, string>());

    private static OrderChange Change(OrderStatus status, OrderStatus? previous, IReadOnlyList<Guid>? drivers = null,
        PaymentMethod method = PaymentMethod.MtnMobileMoney, DateTime? paidAt = null, bool refundPending = false,
        OrderChangeKind kind = OrderChangeKind.Status)
    {
        var order = new Order
        {
            Id = Guid.NewGuid(), Reference = "BX-1042", ClientId = Guid.NewGuid(), Status = status, PaymentMethod = method,
            Total = 25_500, DeliveryLandmark = "Rue des Cocotiers, Akwa", DeliveryPhone = "+237690000042", PaidAt = paidAt,
            Client = new AppUser { FullName = "Aïcha Ngono" },
        };
        if (refundPending)
        {
            order.Payments.Add(new api.shippingVin.light.Payments.Payment { Method = method, Amount = 25_500, Status = PaymentStatus.RefundPending });
        }

        return new OrderChange(order, previous, null, Guid.NewGuid(), "Cave du Plateau", "Bonapriso", Guid.NewGuid(), Now.UtcDateTime, drivers, kind);
    }

    /// <summary>Service push qui garde les demandes (l'envoi réel est testé avec le répartiteur).</summary>
    private sealed class QueuedPush : IPushService
    {
        public List<PushRequest> Requests { get; } = [];

        public ValueTask SendAsync(Guid userId, string title, string body, IReadOnlyDictionary<string, string>? data = null) =>
            SendAsync(PushRequest.ToUser(userId, new PushMessage(title, body, data ?? new Dictionary<string, string>())));

        public ValueTask SendToStoreAsync(Guid storeId, string title, string body, IReadOnlyDictionary<string, string>? data = null) =>
            SendAsync(PushRequest.ToStore(storeId, new PushMessage(title, body, data ?? new Dictionary<string, string>())));

        public ValueTask SendAsync(PushRequest request)
        {
            Requests.Add(request);
            return ValueTask.CompletedTask;
        }
    }

    private PushDispatcher Dispatcher() =>
        new(new PushQueue(), _services.GetRequiredService<IServiceScopeFactory>(), _sender, NullLogger<PushDispatcher>.Instance);

    private async Task<Guid> UserAsync()
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Utilisateur" };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private async Task<Guid> StoreAsync(Guid ownerId)
    {
        using var scope = _services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var store = new Store
        {
            OwnerId = ownerId, Name = "Cave test", PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999), Address = "Akwa",
            CityId = api.shippingVin.light.Cities.CityConfiguration.DoualaId, Status = StoreStatus.Active, OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        db.Stores.Add(store);
        await db.SaveChangesAsync();
        return store.Id;
    }

    private async Task RegisterAsync(Guid userId, string token)
    {
        using var scope = _services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DeviceService>()
            .RegisterAsync(userId, new RegisterDeviceRequest(token, DevicePlatform.Android, "1.0"), default);
    }

    private async Task<List<string>> TokensAsync(Guid userId)
    {
        using var scope = _services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Devices
            .Where(d => d.UserId == userId).Select(d => d.FcmToken).OrderBy(t => t).ToListAsync();
    }

    private sealed class FakeSender : IPushSender
    {
        public List<(IReadOnlyList<string> Tokens, PushMessage Message)> Sent { get; } = [];
        public HashSet<string> Invalid { get; } = [];
        public bool FailFirst { get; set; }
        public TaskCompletionSource<(IReadOnlyList<string> Tokens, PushMessage Message)> FirstSend { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<IReadOnlyList<string>> SendAsync(IReadOnlyList<string> tokens, PushMessage message, CancellationToken cancellationToken)
        {
            if (FailFirst)
            {
                FailFirst = false;
                throw new InvalidOperationException("Firebase indisponible");
            }

            Sent.Add((tokens, message));
            FirstSend.TrySetResult((tokens, message));
            return Task.FromResult<IReadOnlyList<string>>(tokens.Where(Invalid.Contains).ToList());
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
