using System.Text.Json;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Drivers;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Products;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Drivers;

/// <summary>Livreurs : missions réservées aux livreurs validés et disponibles, documents réservés à l'admin, validation, tuiles.</summary>
public sealed class DriverServiceTests : IDisposable
{
    private static readonly DateTimeOffset OpenNow = new(2026, 12, 16, 11, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"drivers-{Guid.NewGuid():N}.db");
    private readonly List<IDisposable> _disposables = [];
    private readonly SqliteAppDbContext _db;
    private readonly Notifier _notifier = new();
    private readonly AdminFeed _feed = new();
    private readonly RecordingPush _push = new();

    public DriverServiceTests()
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

    // ---------- Missions ----------

    [Fact]
    public async Task Missions_go_only_to_validated_and_available_drivers_of_the_store_city()
    {
        var ready = await DriverAsync("Prêt");
        var unavailable = await DriverAsync("Indisponible", available: false);
        var pending = await DriverAsync("En attente", status: DriverStatus.Pending);
        var suspended = await DriverAsync("Suspendu", status: DriverStatus.Suspended);
        var otherCity = await DriverAsync("Yaoundé", city: CityConfiguration.YaoundeId);
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);

        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        var offered = _notifier.Changes.Last();
        Assert.Equal(OrderStatus.AcceptedByStore, offered.Order.Status);
        Assert.Equal([ready.UserId], offered.MissionDriverUserIds);
        Assert.DoesNotContain(unavailable.UserId, offered.MissionDriverUserIds!);
        Assert.DoesNotContain(pending.UserId, offered.MissionDriverUserIds!);
        Assert.DoesNotContain(suspended.UserId, offered.MissionDriverUserIds!);
        Assert.DoesNotContain(otherCity.UserId, offered.MissionDriverUserIds!);
    }

    [Fact]
    public async Task A_driver_not_validated_or_unavailable_cannot_take_a_mission()
    {
        var pending = await DriverAsync("En attente", status: DriverStatus.Pending);
        var unavailable = await DriverAsync("Indisponible", available: false);
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        Assert.Equal("driver_not_active", (await Assert.ThrowsAsync<ApiException>(() => Orders().AcceptByDriverAsync(order.Reference, pending.Id, default))).Code);
        Assert.Equal("driver_unavailable", (await Assert.ThrowsAsync<ApiException>(() => Orders().AcceptByDriverAsync(order.Reference, unavailable.Id, default))).Code);
        Assert.Equal(OrderStatus.AcceptedByStore, (await Fresh().Orders.SingleAsync()).Status);
    }

    [Fact]
    public async Task Taking_and_delivering_a_cash_mission_updates_the_driver_tiles()
    {
        var driver = await DriverAsync("Paul Mbarga");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        var taken = await Orders().AcceptByDriverAsync(order.Reference, driver.Id, default);
        Assert.True((await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).IsOnMission);
        Assert.Equal("Paul Mbarga", taken.ToClientResponse().Driver!.FullName);
        await Orders().TransitionAsync(order.Reference, OrderStatus.InDelivery, null, _ => true, default);
        await Orders().ConfirmDeliveryAsync(order.Reference, driver.Id, new DeliverMissionRequest(true, IdDocumentType.NationalIdCard, true, order.Total), default);

        var saved = await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id);
        Assert.False(saved.IsOnMission);
        Assert.Equal(1, saved.DeliveriesCount);
        Assert.Equal(order.Total, saved.CashToRemit); // espèces à reverser
        var summary = await Drivers().SummaryAsync(driver.UserId, default); // même journée que la livraison (horloge du test)
        Assert.Equal(1, summary.DeliveredToday);
        Assert.Equal(order.Total, summary.CashToRemit);
    }

    [Fact]
    public async Task A_driver_just_validated_receives_missions_as_soon_as_available()
    {
        var driver = await DriverAsync("Ernest Tchoumi", status: DriverStatus.Pending, available: false);
        await Drivers().SetPhotoAsync(driver.UserId, "https://cdn.test/uploads/profiles/p.jpg", default);
        foreach (var type in DriverDocuments.RequiredFor(VehicleType.Motorbike))
        {
            await Drivers().SubmitDocumentAsync(driver.UserId, new SubmitDriverDocumentRequest(type, $"/files/private/{type}.pdf"), default);
        }

        await Drivers().ApproveAsync(driver.Id, default);
        await Drivers().SetAvailabilityAsync(driver.UserId, true, default);
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        Assert.Equal([driver.UserId], _notifier.Changes.Last().MissionDriverUserIds); // aucune reconnexion nécessaire
        Assert.Equal(OrderStatus.Preparing, (await Orders().AcceptByDriverAsync(order.Reference, driver.Id, default)).Status);

        // Page A3 en direct : validation puis passage « disponible ».
        Assert.Equal(DriverStatus.Active, _feed.Changes[^2].Status);
        Assert.True(_feed.Changes[^1].IsAvailable);
    }

    // ---------- Missions ----------

    [Fact]
    public async Task Two_drivers_accepting_at_the_same_time_only_one_gets_the_mission()
    {
        var first = await DriverAsync("Paul");
        var second = await DriverAsync("Samuel");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        var results = await Task.WhenAll(
            Attempt(() => Missions().AcceptAsync(first.UserId, order.Reference, default)),
            Attempt(() => Missions().AcceptAsync(second.UserId, order.Reference, default)));

        Assert.Single(results, r => r is null);
        Assert.Equal("mission_taken", Assert.Single(results, r => r is not null)!.Code);
        var delivery = Assert.Single(await Fresh().Deliveries.ToListAsync());
        Assert.Equal(DeliveryStatus.Accepted, delivery.Status);
        Assert.Equal(1_000, delivery.DriverEarning); // frais de livraison de Douala
        Assert.Equal(order.Total, delivery.CashToCollect);
        var loser = delivery.DriverId == first.Id ? second : first;
        Assert.Empty((await Missions().ListAsync(loser.UserId, default)).Offered); // la mission a disparu pour l'autre
    }

    [Fact]
    public async Task Accepting_withdraws_the_mission_from_the_other_available_drivers()
    {
        var paul = await DriverAsync("Paul");
        var jean = await DriverAsync("Jean");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        await Missions().AcceptAsync(paul.UserId, order.Reference, default);

        var change = _notifier.Changes.Last(); // diffusée par SignalR : « mission retirée » chez ces livreurs
        Assert.Equal(OrderStatus.AcceptedByStore, change.Previous);
        Assert.Contains(jean.UserId, change.MissionDriverUserIds!);
        Assert.Empty((await Missions().ListAsync(jean.UserId, default)).Offered);
    }

    // ---------- Abandon avant la récupération : mission reproposée ----------

    [Fact]
    public async Task A_driver_who_abandons_before_pickup_is_freed_and_the_mission_is_offered_again_in_the_same_state()
    {
        var paul = await DriverAsync("Paul");
        var jean = await DriverAsync("Jean");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.MtnMobileMoney);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(paul.UserId, order.Reference, default);
        await PayAsync(order);
        await Orders().MarkReadyAsync(order.Reference, storeId, default);

        await Missions().AbandonAsync(paul.UserId, order.Reference, MissionAbandonReason.VehicleBreakdown, default);

        Assert.Equal(OrderStatus.ReadyForPickup, (await Fresh().Orders.SingleAsync()).Status); // payée et prête : rien à refaire
        Assert.Equal(DeliveryStatus.Abandoned, (await Fresh().Deliveries.SingleAsync()).Status);
        Assert.False((await Fresh().Drivers.SingleAsync(d => d.Id == paul.Id)).IsOnMission);
        var change = _notifier.Changes.Last(); // SignalR et push : client, magasin, « Nouvelle mission » aux autres livreurs
        Assert.Equal(OrderChangeKind.DriverAbandoned, change.Kind);
        Assert.Contains(jean.UserId, change.MissionDriverUserIds!);
        Assert.DoesNotContain(paul.UserId, change.MissionDriverUserIds!);
        Assert.Contains((await Missions().ListAsync(jean.UserId, default)).Offered, m => m.Reference == order.Reference && m.IsReady && m.IsPaid);
        Assert.Empty((await Missions().ListAsync(paul.UserId, default)).Offered);
        Assert.Equal("Annulée", MissionOutcome((await Missions().DetailAsync(paul.UserId, order.Reference, default)).Mission)); // son historique

        var back = await Assert.ThrowsAsync<ApiException>(() => Missions().AcceptAsync(paul.UserId, order.Reference, default));
        Assert.Equal("mission_abandoned", back.Code);

        var taken = await Missions().AcceptAsync(jean.UserId, order.Reference, default);
        Assert.Equal(OrderStatus.ReadyForPickup, taken.Mission.OrderStatus); // reprise là où elle en était
        Assert.Equal(OrderChangeKind.DriverReplaced, _notifier.Changes.Last().Kind);
        await Missions().PickUpAsync(jean.UserId, order.Reference, default);
        var delivered = await Missions().DeliverAsync(jean.UserId, order.Reference, new DeliverMissionRequest(true, IdDocumentType.Passport), default);
        Assert.Equal(OrderStatus.Delivered, delivered.Mission.OrderStatus);
        Assert.Equal(1, (await Fresh().Drivers.SingleAsync(d => d.Id == jean.Id)).DeliveriesCount);
    }

    [Fact]
    public async Task A_mission_cannot_be_abandoned_after_pickup_nor_by_another_driver()
    {
        var paul = await DriverAsync("Paul");
        var jean = await DriverAsync("Jean");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(paul.UserId, order.Reference, default);

        var stranger = await Assert.ThrowsAsync<ApiException>(() => Missions().AbandonAsync(jean.UserId, order.Reference, MissionAbandonReason.Other, default));
        await Missions().PickUpAsync(paul.UserId, order.Reference, default);
        var late = await Assert.ThrowsAsync<ApiException>(() => Missions().AbandonAsync(paul.UserId, order.Reference, MissionAbandonReason.Accident, default));

        Assert.Equal(404, stranger.StatusCode);
        Assert.Equal("already_picked_up", late.Code);
        Assert.Equal(DeliveryStatus.PickedUp, (await Fresh().Deliveries.SingleAsync()).Status);
    }

    [Fact]
    public async Task Two_drivers_taking_an_abandoned_mission_at_the_same_time_only_one_gets_it()
    {
        var paul = await DriverAsync("Paul");
        var jean = await DriverAsync("Jean");
        var samuel = await DriverAsync("Samuel");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(paul.UserId, order.Reference, default);
        await Missions().AbandonAsync(paul.UserId, order.Reference, MissionAbandonReason.Other, default);

        var results = await Task.WhenAll(
            Attempt(() => Missions().AcceptAsync(jean.UserId, order.Reference, default)),
            Attempt(() => Missions().AcceptAsync(samuel.UserId, order.Reference, default)));

        Assert.Single(results, r => r is null);
        Assert.Equal("mission_taken", Assert.Single(results, r => r is not null)!.Code);
        Assert.Single(await Fresh().Deliveries.Where(d => d.Status == DeliveryStatus.Accepted).ToListAsync());
        Assert.Equal(OrderStatus.Preparing, (await Fresh().Orders.SingleAsync()).Status);
    }

    [Fact]
    public async Task A_driver_of_another_city_does_not_see_the_mission()
    {
        var douala = await DriverAsync("Douala");
        var yaounde = await DriverAsync("Yaoundé", city: CityConfiguration.YaoundeId);
        var unavailable = await DriverAsync("Indisponible", available: false);
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        Assert.Equal(order.Reference, Assert.Single((await Missions().ListAsync(douala.UserId, default)).Offered).Reference);
        Assert.Empty((await Missions().ListAsync(yaounde.UserId, default)).Offered);
        Assert.Empty((await Missions().ListAsync(unavailable.UserId, default)).Offered);
        Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => Missions().DetailAsync(yaounde.UserId, order.Reference, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => Missions().AcceptAsync(yaounde.UserId, order.Reference, default))).StatusCode);
    }

    [Fact]
    public async Task Client_contact_is_shown_only_after_accepting_and_pickup_starts_the_delivery()
    {
        var driver = await DriverAsync("Paul");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);

        var offered = await Missions().DetailAsync(driver.UserId, order.Reference, default);
        Assert.Equal(MissionState.Offered, offered.Mission.State);
        Assert.Null(offered.ClientPhone);
        Assert.Equal(order.Total, offered.Mission.CashToCollect); // « À encaisser »

        var accepted = await Missions().AcceptAsync(driver.UserId, order.Reference, default);
        Assert.Equal(MissionState.Current, accepted.Mission.State);
        Assert.Equal("+237690000099", accepted.ClientPhone);
        Assert.Equal("Client", accepted.ClientName);
        Assert.Equal(("Rosé", 1, (int?)75), (accepted.Lines[0].ProductName, accepted.Lines[0].Quantity, accepted.Lines[0].VolumeCl)); // « 75 cl »
        Assert.Equal("Aïcha N.", MissionService.ShortName("Aïcha  Ngono"));
        Assert.Equal(OpenNow.UtcDateTime.AddMinutes(15), offered.Mission.ReadyBy); // « prête à » : accord du magasin + 15 min
        Assert.Single((await Missions().ListAsync(driver.UserId, default)).Current);

        var pickedUp = await Missions().PickUpAsync(driver.UserId, order.Reference, default);
        Assert.Equal(OrderStatus.InDelivery, pickedUp.Mission.OrderStatus);
        Assert.Equal(DeliveryStatus.PickedUp, pickedUp.Mission.DeliveryStatus);
        Assert.NotNull((await Fresh().Deliveries.SingleAsync()).PickedUpAt);
        Assert.Equal(OrderStatus.InDelivery, _notifier.Changes.Last().Order.Status); // client et magasin prévenus
    }

    [Fact]
    public async Task Pickup_is_refused_before_mobile_money_payment()
    {
        var driver = await DriverAsync("Paul");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.MtnMobileMoney);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(driver.UserId, order.Reference, default); // attente du paiement

        var error = await Assert.ThrowsAsync<ApiException>(() => Missions().PickUpAsync(driver.UserId, order.Reference, default));

        Assert.Equal("not_ready_for_pickup", error.Code);
    }

    [Fact]
    public async Task A_cancelled_order_abandons_the_delivery_and_frees_the_driver()
    {
        var driver = await DriverAsync("Paul");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.MtnMobileMoney);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(driver.UserId, order.Reference, default);

        await Orders().TransitionAsync(order.Reference, OrderStatus.Cancelled, null, _ => true, default);

        Assert.Equal(DeliveryStatus.Abandoned, (await Fresh().Deliveries.SingleAsync()).Status);
        Assert.False((await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).IsOnMission);
        Assert.Single((await Missions(DateTimeOffset.UtcNow).ListAsync(driver.UserId, default)).DoneToday);
    }

    // ---------- Remise et échec (écran Remise) ----------

    [Fact]
    public async Task A_delivery_without_the_id_check_is_refused()
    {
        var driver = await DriverAsync("Paul");
        var order = await OnTheWayAsync(driver, PaymentMethod.CashOnDelivery);

        var unchecked_ = await Assert.ThrowsAsync<ApiException>(() => Missions().DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(false, IdDocumentType.NationalIdCard, true, order.Total), default));
        var noDocument = await Assert.ThrowsAsync<ApiException>(() => Missions().DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(true, null, true, order.Total), default));

        Assert.Equal((400, "age_not_verified"), (unchecked_.StatusCode, unchecked_.Code));
        Assert.Equal(400, noDocument.StatusCode);
        Assert.Equal(OrderStatus.InDelivery, (await Fresh().Orders.SingleAsync()).Status);
        Assert.Empty(await Fresh().Payments.ToListAsync());
        var validation = new shared.shippingVin.light.Validation.DeliverMissionRequestValidator()
            .Validate(new DeliverMissionRequest(false, IdDocumentType.NationalIdCard));
        Assert.Contains(validation.Errors, e => e.ErrorCode == "age_not_verified"); // 400 de la route, avant le service
    }

    [Fact]
    public async Task A_cash_delivery_needs_the_exact_amount_and_keeps_the_proof_of_the_id_check()
    {
        var driver = await DriverAsync("Paul");
        var order = await OnTheWayAsync(driver, PaymentMethod.CashOnDelivery);

        var notCollected = await Assert.ThrowsAsync<ApiException>(() => Missions().DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(true, IdDocumentType.Passport, false, null), default));
        var wrongAmount = await Assert.ThrowsAsync<ApiException>(() => Missions().DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(true, IdDocumentType.Passport, true, order.Total - 500), default));
        Assert.Equal("cash_not_collected", notCollected.Code);
        Assert.Equal("cash_amount_mismatch", wrongAmount.Code);
        Assert.Equal(OrderStatus.InDelivery, (await Fresh().Orders.SingleAsync()).Status);

        var delivered = await Missions().DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(true, IdDocumentType.Passport, true, order.Total), default);

        Assert.Equal(OrderStatus.Delivered, delivered.Mission.OrderStatus);
        Assert.Equal(MissionState.Done, delivered.Mission.State);
        var delivery = await Fresh().Deliveries.SingleAsync(); // preuve : qui (DriverId), quand, quelle pièce
        Assert.Equal((DeliveryStatus.Delivered, true, IdDocumentType.Passport, true), (delivery.Status, delivery.AgeVerified, delivery.IdDocument, delivery.CashCollected));
        Assert.Equal(driver.Id, delivery.DriverId);
        Assert.Equal(OpenNow.UtcDateTime, delivery.DeliveredAt);
        var saved = await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id);
        Assert.Equal((1, order.Total, false), (saved.DeliveriesCount, saved.CashToRemit, saved.IsOnMission));
    }

    [Fact]
    public async Task An_age_failure_reports_the_client_refunds_mobile_money_and_returns_the_stock()
    {
        var driver = await DriverAsync("Paul");
        var order = await OnTheWayAsync(driver, PaymentMethod.MtnMobileMoney);
        Assert.Equal(9, (await Fresh().Products.SingleAsync()).Stock);

        var failed = await Missions().FailAsync(driver.UserId, order.Reference, DeliveryFailureReason.CustomerMinor, default);

        Assert.Equal(OrderStatus.DeliveryFailed, failed.Mission.OrderStatus);
        var delivery = await Fresh().Deliveries.SingleAsync();
        Assert.Equal((DeliveryStatus.Failed, DeliveryFailureReason.CustomerMinor, false), (delivery.Status, delivery.FailureReason, delivery.AgeVerified));
        Assert.Equal(OpenNow.UtcDateTime, delivery.FailedAt);
        Assert.False((await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).IsOnMission);
        Assert.Equal(10, (await Fresh().Products.SingleAsync()).Stock); // colis rapporté au magasin
        Assert.Equal(PaymentStatus.RefundPending, (await Fresh().Payments.SingleAsync()).Status); // « À rembourser » (A4)
        Assert.Equal(OrderStatus.DeliveryFailed, _notifier.Changes.Last().Order.Status); // client et magasin prévenus

        var report = await Fresh().CustomerReports.SingleAsync();
        Assert.Equal((order.ClientId, order.Id, CustomerReportType.AgeRefusedAtDelivery, false),
            (report.ClientId, report.OrderId, report.Type, report.IsHandled));
        var a5 = await new api.shippingVin.light.Customers.CustomerReportQueries(Fresh()).ListAsync(1, 20, default); // page A5 « Clients »
        var line = Assert.Single(a5.Items);
        Assert.Equal(("Client", order.Reference, CustomerReportType.AgeRefusedAtDelivery), (line.ClientName, line.OrderReference, line.Type));
        Assert.Contains("Client mineur", line.Comment);
    }

    [Fact]
    public async Task Other_failures_neither_report_the_client_nor_refund()
    {
        var driver = await DriverAsync("Paul");
        var order = await OnTheWayAsync(driver, PaymentMethod.MtnMobileMoney);

        await Missions().FailAsync(driver.UserId, order.Reference, DeliveryFailureReason.CustomerAbsent, default);

        Assert.Equal(OrderStatus.DeliveryFailed, (await Fresh().Orders.SingleAsync()).Status);
        Assert.Equal(DeliveryFailureReason.CustomerAbsent, (await Fresh().Deliveries.SingleAsync()).FailureReason);
        Assert.Empty(await Fresh().CustomerReports.ToListAsync());
        Assert.Equal(PaymentStatus.Paid, (await Fresh().Payments.SingleAsync()).Status);
        Assert.Equal(10, (await Fresh().Products.SingleAsync()).Stock);
    }

    [Fact]
    public async Task Only_the_missions_driver_can_fail_it_once_on_the_way()
    {
        var driver = await DriverAsync("Paul");
        var other = await DriverAsync("Jean");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(driver.UserId, order.Reference, default);

        var early = await Assert.ThrowsAsync<ApiException>(() => Missions().FailAsync(driver.UserId, order.Reference, DeliveryFailureReason.AddressNotFound, default));
        await Missions().PickUpAsync(driver.UserId, order.Reference, default);
        var stranger = await Assert.ThrowsAsync<ApiException>(() => Missions().FailAsync(other.UserId, order.Reference, DeliveryFailureReason.AddressNotFound, default));

        Assert.Equal("invalid_transition", early.Code); // pas encore récupérée
        Assert.Equal(404, stranger.StatusCode);
        Assert.Equal(OrderStatus.InDelivery, (await Fresh().Orders.SingleAsync()).Status);
    }

    [Fact]
    public async Task The_client_is_age_verified_after_a_first_handover_with_the_id_check()
    {
        // Badge « Âge vérifié » du Profil : calculé depuis les remises, rien n'est stocké.
        var driver = await DriverAsync("Paul");
        var refused = await OnTheWayAsync(driver, PaymentMethod.CashOnDelivery);
        await Missions().FailAsync(driver.UserId, refused.Reference, DeliveryFailureReason.AgeNotProven, default);
        var client = await Fresh().Users.SingleAsync(u => u.Id == refused.ClientId);

        Assert.False((await Fresh().ProfileAsync(client, ["Client"])).AgeVerified); // pièce refusée : pas vérifié

        var delivered = await OnTheWayAsync(driver, PaymentMethod.CashOnDelivery);
        await _db.Orders.Where(o => o.Id == delivered.Id).ExecuteUpdateAsync(s => s.SetProperty(o => o.ClientId, client.Id));
        await Missions().DeliverAsync(driver.UserId, delivered.Reference,
            new DeliverMissionRequest(true, IdDocumentType.NationalIdCard, true, delivered.Total), default);

        var profile = await Fresh().ProfileAsync(client, ["Client"]);
        Assert.True(profile.AgeVerified);
    }

    [Fact]
    public async Task Sending_the_same_outcome_again_is_refused_and_the_mission_shows_it_was_recorded()
    {
        // L'app renvoie une remise ou un échec gardé hors réseau : si la 1re tentative avait abouti (réponse perdue),
        // le renvoi est refusé (4xx) et la mission relue montre l'action déjà enregistrée : rien n'est compté deux fois.
        var driver = await DriverAsync("Paul");
        var delivered = await OnTheWayAsync(driver, PaymentMethod.CashOnDelivery);
        var request = new DeliverMissionRequest(true, IdDocumentType.NationalIdCard, true, delivered.Total);
        await Missions().DeliverAsync(driver.UserId, delivered.Reference, request, default);

        var again = await Assert.ThrowsAsync<ApiException>(() => Missions().DeliverAsync(driver.UserId, delivered.Reference, request, default));

        Assert.InRange(again.StatusCode, 400, 499); // refus définitif : l'app relit la mission au lieu de réessayer
        Assert.Equal(DeliveryStatus.Delivered, (await Missions().DetailAsync(driver.UserId, delivered.Reference, default)).Mission.DeliveryStatus);
        var saved = await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id);
        Assert.Equal((1, delivered.Total), (saved.DeliveriesCount, saved.CashToRemit));

        var failed = await OnTheWayAsync(driver, PaymentMethod.MtnMobileMoney);
        await Missions().FailAsync(driver.UserId, failed.Reference, DeliveryFailureReason.AgeNotProven, default);

        var failedAgain = await Assert.ThrowsAsync<ApiException>(() => Missions().FailAsync(driver.UserId, failed.Reference, DeliveryFailureReason.AgeNotProven, default));

        Assert.InRange(failedAgain.StatusCode, 400, 499);
        Assert.Equal(DeliveryStatus.Failed, (await Missions().DetailAsync(driver.UserId, failed.Reference, default)).Mission.DeliveryStatus);
        Assert.Single(await Fresh().CustomerReports.ToListAsync()); // un seul signalement dans A5
    }

    // ---------- Livraison estimée (écran 11 Suivi) ----------

    [Fact]
    public async Task The_tracking_shows_a_ten_minute_slot_that_moves_when_the_driver_picks_up()
    {
        var driver = await DriverAsync("Paul");
        var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
        var atStore = await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        Assert.Null(atStore.ToClientResponse().EstimatedDeliveryFrom); // pas encore de livreur

        // 12 h 00 (Douala) : livreur trouvé → 12 h + 15 (magasin) + 25 (livreur) = 12 h 40 → 12 h 40 – 12 h 50
        var accepted = (await Orders().AcceptByDriverAsync(order.Reference, driver.Id, default)).ToClientResponse();
        Assert.Equal((At(40), At(50)), (accepted.EstimatedDeliveryFrom, accepted.EstimatedDeliveryTo));

        // 12 h 12 : prête → 12 h 12 + 25 = 12 h 37 → 12 h 30 – 12 h 40
        var ready = (await Orders(OpenNow.AddMinutes(12)).MarkReadyAsync(order.Reference, storeId, default)).ToClientResponse();
        Assert.Equal((At(30), At(40)), (ready.EstimatedDeliveryFrom, ready.EstimatedDeliveryTo));

        // 12 h 20 : « J'ai récupéré la commande » → 12 h 45 → 12 h 40 – 12 h 50
        await Missions(OpenNow.AddMinutes(20)).PickUpAsync(driver.UserId, order.Reference, default);
        var onTheWay = await ClientViewAsync(order.Reference);
        Assert.Equal((At(40), At(50)), (onTheWay.EstimatedDeliveryFrom, onTheWay.EstimatedDeliveryTo));

        // 12 h 38 : livrée → plus d'estimation ; moyennes du magasin (12 min) et du livreur (18 min) mises à jour.
        await Missions(OpenNow.AddMinutes(38)).DeliverAsync(driver.UserId, order.Reference,
            new DeliverMissionRequest(true, IdDocumentType.NationalIdCard, true, order.Total), default);
        Assert.Null((await ClientViewAsync(order.Reference)).EstimatedDeliveryFrom);
        Assert.Equal(12, (await Fresh().Stores.SingleAsync(s => s.Id == storeId)).AveragePreparationMinutes);
        Assert.Equal(18, (await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).AverageDeliveryMinutes);
        Assert.Equal(At(12), (await Fresh().Orders.SingleAsync()).ReadyAt);
    }

    [Fact]
    public async Task The_averages_use_the_last_orders_of_the_store_and_the_driver()
    {
        var driver = await DriverAsync("Paul");
        foreach (var (prepare, deliver, driverAverage) in new[] { (10, 20, 20), (20, 30, 25) })
        {
            var (order, storeId) = await PlacedOrderAsync(PaymentMethod.CashOnDelivery);
            await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
            await Orders().AcceptByDriverAsync(order.Reference, driver.Id, default);
            await Orders(OpenNow.AddMinutes(prepare)).MarkReadyAsync(order.Reference, storeId, default);
            await Missions(OpenNow.AddMinutes(prepare)).PickUpAsync(driver.UserId, order.Reference, default);
            await Missions(OpenNow.AddMinutes(prepare + deliver)).DeliverAsync(driver.UserId, order.Reference,
                new DeliverMissionRequest(true, IdDocumentType.Passport, true, order.Total), default);
            Assert.Equal(prepare, (await Fresh().Stores.SingleAsync(s => s.Id == storeId)).AveragePreparationMinutes); // un magasin par commande
            Assert.Equal(driverAverage, (await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).AverageDeliveryMinutes); // 20, puis (20 + 30) / 2
        }
    }

    // ---------- Inscription, documents, validation ----------

    [Fact]
    public async Task Availability_needs_a_validated_account_and_validation_needs_photo_and_documents()
    {
        var driver = await DriverAsync("Nouveau", status: DriverStatus.Pending, available: false, vehicle: VehicleType.Motorbike);
        var service = Drivers();

        Assert.Equal("driver_not_active", (await Assert.ThrowsAsync<ApiException>(() => service.SetAvailabilityAsync(driver.UserId, true, default))).Code);
        var missing = await Assert.ThrowsAsync<ApiException>(() => service.ApproveAsync(driver.Id, default));
        Assert.Equal("documents_missing", missing.Code);
        Assert.Contains("photo", missing.Message);
        Assert.Contains("Permis de conduire", missing.Message);

        await service.SetPhotoAsync(driver.UserId, "https://cdn.test/uploads/profiles/p.jpg", default);
        foreach (var type in DriverDocuments.RequiredFor(VehicleType.Motorbike))
        {
            await service.SubmitDocumentAsync(driver.UserId, new SubmitDriverDocumentRequest(type, $"/files/private/{type}.pdf"), default);
        }

        var approved = await service.ApproveAsync(driver.Id, default);
        Assert.Equal(DriverStatus.Active, approved.Driver.Status);
        Assert.NotNull(approved.Driver.ValidatedAt);
        Assert.True((await Drivers().SetAvailabilityAsync(driver.UserId, true, default)).IsAvailable);
    }

    [Fact]
    public async Task A_bicycle_driver_only_needs_the_id_card()
    {
        Assert.Equal([DriverDocumentType.IdCard], DriverDocuments.RequiredFor(VehicleType.Bicycle));
        var driver = await DriverAsync("Cycliste", status: DriverStatus.Pending, available: false, vehicle: VehicleType.Bicycle);
        await Drivers().SetPhotoAsync(driver.UserId, "https://cdn.test/uploads/profiles/p.jpg", default);
        await Drivers().SubmitDocumentAsync(driver.UserId, new SubmitDriverDocumentRequest(DriverDocumentType.IdCard, "/files/private/cni.pdf"), default);

        Assert.Equal(DriverStatus.Active, (await Drivers().ApproveAsync(driver.Id, default)).Driver.Status);
        Assert.Contains((driver.UserId, "Compte livreur validé"), _push.Sent); // notification push au livreur
    }

    [Fact]
    public async Task Documents_are_visible_only_to_the_admin()
    {
        var driver = await DriverAsync("Nouveau", status: DriverStatus.Pending, available: false);
        await Drivers().SubmitDocumentAsync(driver.UserId, new SubmitDriverDocumentRequest(DriverDocumentType.IdCard, "/files/private/cni-secret.pdf"), default);

        var profile = await Drivers().ProfileAsync(driver.UserId, default);
        var json = JsonSerializer.Serialize(profile, ApiJsonContext.Default.DriverProfileResponse);
        Assert.DoesNotContain("cni-secret", json); // le livreur voit le type et la date, pas le fichier
        Assert.Equal(DriverDocumentType.IdCard, Assert.Single(profile.Documents).Type);
        Assert.Contains(DriverDocumentType.DrivingLicense, profile.MissingDocuments);

        var admin = await Drivers().DetailAsync(driver.Id, default);
        Assert.Equal("/files/private/cni-secret.pdf", Assert.Single(admin.Documents).FileUrl);
    }

    [Fact]
    public async Task A_rejected_driver_who_sends_a_document_again_is_reviewed_again()
    {
        var driver = await DriverAsync("Refusé", status: DriverStatus.Pending, available: false);
        var rejected = await Drivers().RejectAsync(driver.Id, "Permis illisible", default);
        Assert.Equal(DriverStatus.Rejected, rejected.Driver.Status);
        Assert.Equal("Permis illisible", (await Drivers().ProfileAsync(driver.UserId, default)).RejectionReason);

        var resent = await Drivers().SubmitDocumentAsync(driver.UserId, new SubmitDriverDocumentRequest(DriverDocumentType.DrivingLicense, "/files/private/permis-2.pdf"), default);

        Assert.Equal(DriverStatus.Pending, resent.Status);
    }

    [Fact]
    public async Task Suspending_makes_the_driver_unavailable_and_reactivating_restores_the_account()
    {
        var driver = await DriverAsync("Actif");

        var suspended = await Drivers().SuspendAsync(driver.Id, default);
        Assert.Equal(DriverStatus.Suspended, suspended.Driver.Status);
        Assert.False(suspended.Driver.IsAvailable);
        Assert.Equal("driver_not_active", (await Assert.ThrowsAsync<ApiException>(() => Drivers().SetAvailabilityAsync(driver.UserId, true, default))).Code);

        Assert.Equal(DriverStatus.Active, (await Drivers().ReactivateAsync(driver.Id, default)).Driver.Status);
        Assert.Equal("invalid_driver_status", (await Assert.ThrowsAsync<ApiException>(() => Drivers().ReactivateAsync(driver.Id, default))).Code);
    }

    [Fact]
    public async Task Admin_records_cash_handed_back_by_the_driver()
    {
        var driver = await DriverAsync("Paul Mbarga");
        await Fresh().Drivers.Where(d => d.Id == driver.Id).ExecuteUpdateAsync(u => u.SetProperty(d => d.CashToRemit, 48_000m));
        var admin = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Admin Test" };
        _db.Users.Add(admin);
        await _db.SaveChangesAsync();

        var after = await Drivers().RecordCashRemittanceAsync(driver.Id, 20_000, admin.Id, default);

        Assert.Equal(28_000, after.Driver.CashToRemit);
        var remittance = Assert.Single(after.Remittances!);
        Assert.Equal(20_000, remittance.Amount);
        Assert.Equal("Admin Test", remittance.ReceivedByName);
        Assert.Equal(28_000, (await Fresh().Drivers.SingleAsync(d => d.Id == driver.Id)).CashToRemit);
        Assert.Equal(DriverStatus.Active, _feed.Changes.Last().Status); // page A3 en direct

        var tooMuch = await Assert.ThrowsAsync<ApiException>(() => Drivers().RecordCashRemittanceAsync(driver.Id, 30_000, admin.Id, default));
        Assert.Equal("cash_amount_too_high", tooMuch.Code);
        Assert.Single(await Fresh().CashRemittances.ToListAsync());

        var rest = await Drivers().RecordCashRemittanceAsync(driver.Id, 28_000, admin.Id, default);
        Assert.Equal(0, rest.Driver.CashToRemit);
        Assert.Equal(2, rest.Remittances!.Count);
    }

    [Fact]
    public async Task Admin_list_filters_and_counts_drivers()
    {
        await DriverAsync("Paul Disponible");
        await DriverAsync("Awa Attente", status: DriverStatus.Pending, available: false);
        await DriverAsync("Jean Suspendu", status: DriverStatus.Suspended, available: false);
        var onMission = await DriverAsync("Samuel Mission");
        await Fresh().Drivers.Where(d => d.Id == onMission.Id).ExecuteUpdateAsync(s => s.SetProperty(d => d.IsOnMission, true));

        var all = await Drivers().ListAsync(AdminDriverFilter.All, null, null, 1, 20, default);
        Assert.Equal(new AdminDriverCounts(4, 1, 1, 1, 1), all.Counts);
        Assert.Equal("Awa Attente", all.Page.Items[0].FullName); // à valider d'abord

        Assert.Equal("Paul Disponible", Assert.Single((await Drivers().ListAsync(AdminDriverFilter.Available, null, null, 1, 20, default)).Page.Items).FullName);
        Assert.Equal("Samuel Mission", Assert.Single((await Drivers().ListAsync(AdminDriverFilter.OnMission, null, null, 1, 20, default)).Page.Items).FullName);
        Assert.Equal("Jean Suspendu", Assert.Single((await Drivers().ListAsync(AdminDriverFilter.All, null, "jean", 1, 20, default)).Page.Items).FullName);
    }

    // ---------- Outils ----------

    private async Task<Driver> DriverAsync(string name, DriverStatus status = DriverStatus.Active, bool available = true,
        Guid? city = null, VehicleType vehicle = VehicleType.Motorbike)
    {
        var driver = new Driver
        {
            User = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = name, PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999) },
            CityId = city ?? CityConfiguration.DoualaId, Vehicle = vehicle, Status = status, IsAvailable = available,
        };
        _db.Drivers.Add(driver);
        await _db.SaveChangesAsync();
        return driver;
    }

    private async Task<(Order Order, Guid StoreId)> PlacedOrderAsync(PaymentMethod method)
    {
        var client = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Client" };
        var store = new Store
        {
            Owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" },
            Name = "Cave test", PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999), Address = "Akwa, Douala",
            CityId = CityConfiguration.DoualaId, Status = StoreStatus.Active, IsAcceptingOrders = true, OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        _db.AddRange(client, store);
        await _db.SaveChangesAsync();
        var product = new Product
        {
            StoreId = store.Id, CategoryId = await _db.Categories.Select(c => c.Id).FirstAsync(), Name = "Rosé", Price = 8_000, Stock = 10, IsActive = true, VolumeCl = 75,
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        var order = await Orders().CreateAsync(client.Id, new CreateOrderRequest(store.Id, [new OrderLineRequest(product.Id, 1)], method,
            new DeliveryAddressRequest(null, null, null, "690000099")), default);
        return (order, store.Id);
    }

    /// <summary>Mission acceptée par le livreur et récupérée (Mobile Money : payée d'abord, paiement enregistré).</summary>
    private async Task<Order> OnTheWayAsync(Driver driver, PaymentMethod method)
    {
        var (order, storeId) = await PlacedOrderAsync(method);
        await Orders().AcceptByStoreAsync(order.Reference, storeId, default);
        await Missions().AcceptAsync(driver.UserId, order.Reference, default);
        if (method != PaymentMethod.CashOnDelivery)
        {
            _db.Payments.Add(new api.shippingVin.light.Payments.Payment
            {
                OrderId = order.Id, Method = method, Amount = order.Total, Status = PaymentStatus.Paid, Provider = "notchpay",
                ConfirmedAt = OpenNow.UtcDateTime,
            });
            await _db.SaveChangesAsync();
            await Orders().TransitionAsync(order.Reference, OrderStatus.Paid, null, _ => true, default);
            await Orders().TransitionAsync(order.Reference, OrderStatus.Preparing, null, _ => true, default);
        }

        await Missions().PickUpAsync(driver.UserId, order.Reference, default);
        return order;
    }

    /// <summary>Paiement Mobile Money enregistré, commande payée puis en préparation.</summary>
    private async Task PayAsync(Order order)
    {
        _db.Payments.Add(new api.shippingVin.light.Payments.Payment
        {
            OrderId = order.Id, Method = order.PaymentMethod, Amount = order.Total, Status = PaymentStatus.Paid, Provider = "notchpay",
            ConfirmedAt = OpenNow.UtcDateTime,
        });
        await _db.SaveChangesAsync();
        await Orders().TransitionAsync(order.Reference, OrderStatus.Paid, null, _ => true, default);
        await Orders().TransitionAsync(order.Reference, OrderStatus.Preparing, null, _ => true, default);
    }

    /// <summary>Libellé de l'historique du jour, comme dans l'app livreur.</summary>
    private static string MissionOutcome(MissionSummaryResponse m) => m.DeliveryStatus switch
    {
        DeliveryStatus.Delivered => "Livrée",
        DeliveryStatus.Failed => "Échouée",
        DeliveryStatus.Abandoned => "Annulée",
        _ => "En cours",
    };

    /// <summary>12 h + n minutes à Douala (11 h + n UTC).</summary>
    private static DateTime At(int minutes) => OpenNow.UtcDateTime.AddMinutes(minutes);

    /// <summary>Détail de commande vu par le client (écran 11 Suivi).</summary>
    private async Task<shared.shippingVin.light.Contracts.Orders.OrderResponse> ClientViewAsync(string reference) =>
        (await Fresh().Orders.Include(o => o.Lines).Include(o => o.Store).Include(o => o.Payments)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .SingleAsync(o => o.Reference == reference)).ToClientResponse();

    private SqliteAppDbContext NewContext()
    {
        var connection = new SqliteConnection($"Data Source={_path};Default Timeout=30");
        connection.Open();
        SqliteFunctionsInterceptor.Register(connection);
        var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>().UseSqlite(connection).UseSnakeCaseNamingConvention().Options);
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

    private MissionService Missions(DateTimeOffset? now = null)
    {
        var db = NewContext();
        return new MissionService(db, new OrderService(db, new SettingsService(db, new MemoryCache(new MemoryCacheOptions())),
            new FixedTime(now ?? OpenNow), Options.Create(new PhoneOptions()), _notifier, NullLogger<OrderService>.Instance), new FixedTime(now ?? OpenNow));
    }

    private static async Task<ApiException?> Attempt(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (ApiException ex)
        {
            return ex;
        }
    }

    /// <summary>L'inscription (AccountService, Identity) est jouée par les scénarios de bout en bout (tests/e2e).</summary>
    private DriverService Drivers(DateTimeOffset? now = null) =>
        new(NewContext(), null!, _feed, _push, new FixedTime(now ?? OpenNow), NullLogger<DriverService>.Instance);

    /// <summary>Notifications push demandées (envoi réel : tests Push).</summary>
    private sealed class RecordingPush : api.shippingVin.light.Push.IPushService
    {
        public List<(Guid UserId, string Title)> Sent { get; } = [];

        public ValueTask SendAsync(Guid userId, string title, string body, IReadOnlyDictionary<string, string>? data = null)
        {
            Sent.Add((userId, title));
            return ValueTask.CompletedTask;
        }

        public ValueTask SendToStoreAsync(Guid storeId, string title, string body, IReadOnlyDictionary<string, string>? data = null) =>
            ValueTask.CompletedTask;

        public ValueTask SendAsync(api.shippingVin.light.Push.PushRequest request) => ValueTask.CompletedTask;
    }

    private sealed class AdminFeed : IAdminFeed
    {
        public List<DriverChangedEvent> Changes { get; } = [];

        public Task DriverChangedAsync(DriverChangedEvent change, CancellationToken cancellationToken)
        {
            Changes.Add(change);
            return Task.CompletedTask;
        }
    }

    private sealed class Notifier : IOrderNotifier
    {
        public List<OrderChange> Changes { get; } = [];

        public Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
        {
            Changes.Add(change);
            return Task.CompletedTask;
        }

        public Task NotifyPaymentAsync(Guid clientId, PaymentStatusChangedEvent payment, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task AlertAdminsAsync(PaymentAlertEvent alert, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
