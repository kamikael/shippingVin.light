using System.Text.Json;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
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
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Settings;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Tests.Orders;

/// <summary>
/// Création et transitions de commandes sur une vraie base SQLite (fichier temporaire, migrations appliquées) :
/// une connexion par contexte, pour tester aussi deux commandes simultanées.
/// </summary>
public sealed class OrderServiceTests : IDisposable
{
    /// <summary>Mercredi 16/12/2026, 12:00 à Douala (UTC+1) : magasins ouverts (9 h – 21 h).</summary>
    private static readonly DateTimeOffset OpenNow = new(2026, 12, 16, 11, 0, 0, TimeSpan.Zero);

    /// <summary>Même jour, 23:00 à Douala : fermé.</summary>
    private static readonly DateTimeOffset ClosedNow = new(2026, 12, 16, 22, 0, 0, TimeSpan.Zero);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"orders-{Guid.NewGuid():N}.db");
    private readonly List<SqliteAppDbContext> _contexts = [];
    private readonly List<SqliteConnection> _connections = [];
    private readonly SqliteAppDbContext _db;
    private readonly RecordingNotifier _notifier = new();

    public OrderServiceTests()
    {
        _db = NewContext();
        _db.Database.Migrate();
    }

    public void Dispose()
    {
        foreach (var context in _contexts)
        {
            context.Dispose();
        }

        foreach (var connection in _connections)
        {
            connection.Dispose();
        }

        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    // ---------- Création ----------

    [Fact]
    public async Task Totals_and_commission_are_computed_from_database_prices()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);
        var beer = await AddProductAsync(store, "Heineken 33 cl", price: 1_000, promoPrice: 800, stock: 50);

        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 2), (beer, 6)), default);

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Matches(@"^BX-\d{4,}$", order.Reference);
        Assert.Equal(2 * 25_000 + 6 * 800, order.Subtotal); // promo appliquée
        Assert.Equal(1_000, order.DeliveryFee); // frais de Douala
        Assert.Equal(order.Subtotal + 1_000, order.Total);
        Assert.Equal(10m, order.CommissionPercent); // taux des paramètres, copié
        Assert.Equal(5_480, order.CommissionAmount); // 10 % de 54 800 (hors frais de livraison)
        Assert.Equal("+237690000099", order.DeliveryPhone); // normalisé
    }

    [Fact]
    public async Task Prices_sent_by_the_client_are_ignored()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);

        // Requête trafiquée : prix et total ajoutés à la main. Ces champs n'existent pas dans le contrat : ignorés.
        var json = $$"""
            {
              "storeId": "{{store.Id}}",
              "paymentMethod": "CashOnDelivery",
              "lines": [ { "productId": "{{wine.Id}}", "quantity": 1, "unitPrice": 1, "price": 1 } ],
              "subtotal": 1, "total": 1,
              "delivery": { "latitude": 4.05, "longitude": 9.76, "landmark": "Face pharmacie", "phone": "690000099" }
            }
            """;
        var request = JsonSerializer.Deserialize(json, ApiJsonContext.Default.CreateOrderRequest)!;

        var order = await Service().CreateAsync(client.Id, request, default);

        Assert.Equal(25_000, Assert.Single(order.Lines).UnitPrice);
        Assert.Equal(26_000, order.Total);
    }

    [Fact]
    public async Task Stock_is_reserved_and_the_order_starts_placed()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);

        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 3)), default);

        Assert.Equal(2, await StockOf(wine));
        var saved = await Fresh().Orders.Include(o => o.Lines).SingleAsync(o => o.Reference == order.Reference);
        Assert.Equal(OrderStatus.Placed, saved.Status);
        Assert.Equal(client.Id, saved.ClientId);
        Assert.Equal(store.Id, saved.StoreId);
        Assert.Empty(await Fresh().Deliveries.ToListAsync()); // pas encore de livreur
        Assert.Equal(wine.Id, Assert.Single(saved.Lines).ProductId);
    }

    [Fact]
    public async Task One_header_with_one_line_per_product_and_the_delivery_fee_counted_once()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);
        var beer = await AddProductAsync(store, "Heineken 33 cl", price: 1_000, stock: 50);

        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1), (beer, 4)), default);

        var saved = await Fresh().Orders.Include(o => o.Lines).SingleAsync(o => o.Reference == order.Reference);
        var lines = saved.Lines.OrderBy(l => l.ProductName).ToList();
        Assert.Equal(["Château Margaux", "Heineken 33 cl"], lines.Select(l => l.ProductName));
        Assert.Equal([25_000m, 4_000m], lines.Select(l => l.LineTotal));
        Assert.Equal(29_000, saved.Subtotal);
        Assert.Equal(1_000, saved.DeliveryFee); // sur l'en-tête, une seule fois
        Assert.Equal(29_000 + 1_000, saved.Total);
        Assert.Equal(5, order.ItemCount);
    }

    [Fact]
    public async Task Same_product_on_two_lines_is_merged()
    {
        var (client, store) = await SeedAsync();
        var beer = await AddProductAsync(store, "Castel 65 cl", price: 700, stock: 10);

        var order = await Service().CreateAsync(client.Id, Request(store, (beer, 2), (beer, 3)), default);

        Assert.Equal(5, Assert.Single(order.Lines).Quantity);
        Assert.Equal(5, await StockOf(beer));
    }

    [Fact]
    public async Task Position_outside_the_store_city_zone_is_refused()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var request = Request(store, (wine, 1)) with
        {
            Delivery = new DeliveryAddressRequest(3.8480, 11.5021, "Centre de Yaoundé", "690000099"),
        };

        var error = await Assert.ThrowsAsync<ApiException>(() => Service().CreateAsync(client.Id, request, default));

        Assert.Equal("address_out_of_zone", error.Code);
        Assert.Equal(5, await StockOf(wine)); // rien de réservé
    }

    [Fact]
    public async Task Order_without_gps_uses_the_text_landmark()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var request = Request(store, (wine, 1)) with
        {
            Delivery = new DeliveryAddressRequest(null, null, "Bonanjo, avenue de Gaulle — face pharmacie du Port", "690000099"),
        };

        var order = await Service().CreateAsync(client.Id, request, default);

        Assert.Null(order.DeliveryLatitude);
        Assert.Equal("Bonanjo, avenue de Gaulle — face pharmacie du Port", order.DeliveryLandmark);
    }

    [Fact]
    public async Task Client_can_set_the_position_after_ordering()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)) with
        {
            Delivery = new DeliveryAddressRequest(null, null, "Akwa, face pharmacie", "690000099"),
        }, default);

        await Service().UpdateDeliveryLocationAsync(order.Reference, client.Id,
            new UpdateDeliveryLocationRequest(4.0469, 9.7016, "Akwa, près de la rue Joss — portail bleu"), default);

        var saved = await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference);
        Assert.Equal(4.0469, saved.DeliveryLatitude);
        Assert.Equal(9.7016, saved.DeliveryLongitude);
        Assert.Equal("Akwa, près de la rue Joss — portail bleu", saved.DeliveryLandmark);
        Assert.Equal("+237690000099", saved.DeliveryPhone); // inchangé
    }

    [Fact]
    public async Task Position_cannot_change_once_the_driver_has_left()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        foreach (var step in new[] { OrderStatus.AcceptedByStore, OrderStatus.Preparing, OrderStatus.InDelivery })
        {
            await Service().TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        var error = await Assert.ThrowsAsync<ApiException>(() => Service().UpdateDeliveryLocationAsync(order.Reference, client.Id,
            new UpdateDeliveryLocationRequest(null, null, "Ailleurs"), default));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal("location_locked", error.Code);
    }

    [Fact]
    public async Task Position_update_outside_the_zone_or_by_another_client_is_refused()
    {
        var (client, store) = await SeedAsync();
        var stranger = await AddClientAsync(CityConfiguration.DoualaId);
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);

        var outside = await Assert.ThrowsAsync<ApiException>(() => Service().UpdateDeliveryLocationAsync(order.Reference, client.Id,
            new UpdateDeliveryLocationRequest(3.8480, 11.5021, "Yaoundé"), default));
        var notMine = await Assert.ThrowsAsync<ApiException>(() => Service().UpdateDeliveryLocationAsync(order.Reference, stranger.Id,
            new UpdateDeliveryLocationRequest(null, null, "Piratée"), default));

        Assert.Equal("address_out_of_zone", outside.Code);
        Assert.Equal(404, notMine.StatusCode);
        Assert.Equal("Face pharmacie du Rond-point", (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).DeliveryLandmark);
    }

    [Fact]
    public async Task References_follow_each_other()
    {
        var (client, store) = await SeedAsync();
        var beer = await AddProductAsync(store, "Castel 65 cl", price: 700, stock: 10);

        var first = await Service().CreateAsync(client.Id, Request(store, (beer, 1)), default);
        var second = await Service().CreateAsync(client.Id, Request(store, (beer, 1)), default);

        Assert.Equal("BX-1001", first.Reference);
        Assert.Equal("BX-1002", second.Reference);
    }

    [Fact]
    public async Task Cannot_order_from_a_closed_store()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service(ClosedNow).CreateAsync(client.Id, Request(store, (wine, 1)), default));

        Assert.Equal("store_closed", error.Code);
        Assert.Equal(5, await StockOf(wine)); // rien réservé
    }

    [Fact]
    public async Task Cannot_order_from_a_store_paused_by_its_owner()
    {
        var (client, store) = await SeedAsync(acceptingOrders: false);
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request(store, (wine, 1)), default));

        Assert.Equal("store_closed", error.Code);
    }

    [Theory]
    [InlineData(StoreStatus.Pending)]
    [InlineData(StoreStatus.Suspended)]
    public async Task Cannot_order_from_an_inactive_store(StoreStatus status)
    {
        var (client, store) = await SeedAsync(storeStatus: status);
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request(store, (wine, 1)), default));

        Assert.Equal("store_unavailable", error.Code);
    }

    [Fact]
    public async Task Client_can_order_in_another_city_without_changing_his_default_city()
    {
        var (client, store) = await SeedAsync(clientCity: CityConfiguration.YaoundeId); // client de Yaoundé, magasin de Douala
        await _db.Cities.Where(c => c.Id == CityConfiguration.DoualaId).ExecuteUpdateAsync(s => s.SetProperty(c => c.DeliveryFee, 1_200m));
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);

        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default); // adresse à Douala

        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Equal(1_200, order.DeliveryFee); // frais de la ville du magasin
        Assert.Equal(CityConfiguration.YaoundeId, (await Fresh().Users.SingleAsync(u => u.Id == client.Id)).CityId); // inchangée

        var yaoundeAddress = await Assert.ThrowsAsync<ApiException>(() => Service().CreateAsync(client.Id,
            Request(store, (wine, 1)) with { Delivery = new DeliveryAddressRequest(3.8480, 11.5021, "Centre de Yaoundé", "690000099") }, default));
        Assert.Equal("address_out_of_zone", yaoundeAddress.Code); // livraison dans la ville du magasin seulement
    }

    [Fact]
    public async Task Inactive_or_foreign_products_are_refused_and_nothing_is_reserved()
    {
        var (client, store) = await SeedAsync();
        var (_, otherStore) = await SeedAsync();
        var ok = await AddProductAsync(store, "Heineken 33 cl", price: 1_000, stock: 10);
        var inactive = await AddProductAsync(store, "Ancien vin", price: 5_000, stock: 10, active: false);
        var foreign = await AddProductAsync(otherStore, "Vin d'ailleurs", price: 5_000, stock: 10);

        foreach (var product in new[] { inactive, foreign })
        {
            var error = await Assert.ThrowsAsync<ApiException>(() =>
                Service().CreateAsync(client.Id, Request(store, (ok, 1), (product, 1)), default));
            Assert.Equal("product_unavailable", error.Code);
        }

        Assert.Equal(10, await StockOf(ok));
    }

    [Fact]
    public async Task Insufficient_stock_is_refused_and_the_whole_order_is_rolled_back()
    {
        var (client, store) = await SeedAsync();
        var a = await AddProductAsync(store, "Produit A", price: 1_000, stock: 10);
        var b = await AddProductAsync(store, "Produit B", price: 1_000, stock: 1);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request(store, (a, 2), (b, 2)), default));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal("out_of_stock", error.Code);
        Assert.Equal(10, await StockOf(a)); // décrément de A annulé avec la transaction
        Assert.Equal(1, await StockOf(b));
        Assert.Empty(await Fresh().Orders.ToListAsync());
    }

    [Fact]
    public async Task Disabled_payment_method_is_refused()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Château Margaux", price: 25_000, stock: 5);
        var settings = new SettingsService(Fresh(), new MemoryCache(new MemoryCacheOptions()));
        var current = await settings.GetAsync();
        await settings.UpdateAsync(new UpdatePlatformSettingsRequest(
            current.CommissionPercent, current.MinimumAge, current.StoreAcceptanceTimeoutMinutes, current.DriverSearchTimeoutMinutes,
            MtnMobileMoneyEnabled: false, current.OrangeMoneyEnabled, current.CashOnDeliveryEnabled), client.Id);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default));

        Assert.Equal("payment_method_disabled", error.Code);
    }

    [Fact]
    public async Task Two_clients_ordering_the_last_bottle_only_one_succeeds()
    {
        var (first, store) = await SeedAsync();
        var second = await AddClientAsync(CityConfiguration.DoualaId);
        var lastBottle = await AddProductAsync(store, "Dom Pérignon 2015", price: 150_000, stock: 1);

        // Deux contextes, deux connexions : comme deux requêtes HTTP en parallèle.
        var results = await Task.WhenAll(
            Attempt(() => Service().CreateAsync(first.Id, Request(store, (lastBottle, 1)), default)),
            Attempt(() => Service().CreateAsync(second.Id, Request(store, (lastBottle, 1)), default)));

        Assert.Single(results, r => r is null); // une seule commande créée
        var refused = Assert.Single(results, r => r is not null)!;
        Assert.Equal("out_of_stock", refused.Code);
        Assert.Equal(0, await StockOf(lastBottle));
        Assert.Single(await Fresh().Orders.ToListAsync());
    }

    // ---------- Transitions ----------

    [Fact]
    public async Task Cancelling_returns_the_stock_of_every_line()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var beer = await AddProductAsync(store, "Castel 65 cl", price: 700, stock: 10);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 3), (beer, 4)), default);

        var cancelled = await Service().TransitionAsync(order.Reference, OrderStatus.Cancelled, "  Erreur de produit  ",
            o => o.ClientId == client.Id, default);

        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(5, await StockOf(wine));
        Assert.Equal(10, await StockOf(beer));
    }

    [Fact]
    public async Task Rejection_by_the_store_keeps_the_reason_and_returns_the_stock()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);

        var rejected = await Service().TransitionAsync(order.Reference, OrderStatus.RejectedByStore, "Rupture réelle",
            _ => true, default); // contrôle d'appartenance fait par le contrôleur du magasin

        Assert.Equal("Rupture réelle", rejected.RejectionReason);
        Assert.Equal(5, await StockOf(wine));
    }

    [Fact]
    public async Task Cannot_cancel_after_payment()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.OrangeMoney, (wine, 1)), default);
        foreach (var step in new[] { OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, OrderStatus.Paid })
        {
            await Service().TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().TransitionAsync(order.Reference, OrderStatus.Cancelled, null, o => o.ClientId == client.Id, default));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal(4, await StockOf(wine)); // toujours réservé
        var paid = await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference);
        Assert.NotNull(paid.StoreAcceptedAt);
        Assert.NotNull(paid.DriverAcceptedAt);
        Assert.NotNull(paid.PaidAt);
    }

    [Fact]
    public async Task Another_clients_order_is_not_found()
    {
        var (client, store) = await SeedAsync();
        var stranger = await AddClientAsync(CityConfiguration.DoualaId);
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().TransitionAsync(order.Reference, OrderStatus.Cancelled, null, o => o.ClientId == stranger.Id, default));

        Assert.Equal(404, error.StatusCode);
        Assert.Equal(OrderStatus.Placed, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
    }

    [Fact]
    public async Task Concurrent_change_on_a_stale_order_is_refused()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);

        // Deux lecteurs de la même version ; le premier enregistre, le second doit échouer.
        var a = Fresh();
        var b = Fresh();
        var copyA = await a.Orders.SingleAsync(o => o.Reference == order.Reference);
        var copyB = await b.Orders.SingleAsync(o => o.Reference == order.Reference);
        copyA.Status = OrderStatus.AcceptedByStore;
        await a.SaveChangesAsync();
        copyB.Status = OrderStatus.Cancelled;

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => b.SaveChangesAsync());
    }

    // ---------- Accord du magasin et du livreur ----------

    [Fact]
    public async Task Store_acceptance_starts_the_driver_search_and_offers_the_mission_to_the_city()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);

        var accepted = await Service().AcceptByStoreAsync(order.Reference, store.Id, default);

        Assert.Equal(OrderStatus.AcceptedByStore, accepted.Status);
        Assert.NotNull(accepted.StoreAcceptedAt);
        Assert.False(accepted.ToClientResponse().CanPay); // pas de paiement avant le livreur
        var change = _notifier.Changes.Last();
        Assert.Equal(OrderStatus.Placed, change.Previous);
        Assert.Equal(CityConfiguration.DoualaId, change.CityId); // proposée aux livreurs de la ville du magasin
        Assert.Null(_notifier.Changes.First().Previous); // création : nouvelle commande pour le magasin
    }

    [Fact]
    public async Task A_store_cannot_accept_or_reject_another_stores_order()
    {
        var (client, store) = await SeedAsync();
        var (_, other) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);

        var accept = await Assert.ThrowsAsync<ApiException>(() => Service().AcceptByStoreAsync(order.Reference, other.Id, default));
        var reject = await Assert.ThrowsAsync<ApiException>(() =>
            Service().RejectByStoreAsync(order.Reference, other.Id, OrderRejectionReason.OutOfStock, null, default));

        Assert.Equal(404, accept.StatusCode);
        Assert.Equal(404, reject.StatusCode);
        Assert.Equal(OrderStatus.Placed, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
    }

    [Theory]
    [InlineData(OrderRejectionReason.OutOfStock, null, "Un produit est en rupture de stock.")]
    [InlineData(OrderRejectionReason.StoreClosed, null, "Le magasin est sur le point de fermer.")]
    [InlineData(OrderRejectionReason.Other, "Plus de livreur ce soir", "Refusée par le magasin : Plus de livreur ce soir")]
    public async Task Store_rejection_returns_the_stock_and_suggests_ordering_elsewhere(
        OrderRejectionReason reason, string? details, string expected)
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);

        var rejected = await Service().RejectByStoreAsync(order.Reference, store.Id, reason, details, default);

        Assert.Equal(OrderStatus.RejectedByStore, rejected.Status);
        Assert.Equal(expected, rejected.RejectionReason);
        Assert.Equal(5, await StockOf(wine));
        var change = _notifier.Changes.Last();
        Assert.Equal(expected, change.Reason);
        Assert.True(OrderEvents.StatusChanged(change).SuggestOrderElsewhere);
    }

    [Fact]
    public async Task Driver_acceptance_asks_for_payment_with_mobile_money()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        Assert.False(OrderStateMachine.CanPay(order.Status));
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);

        var found = await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);

        Assert.Equal(OrderStatus.AwaitingPayment, found.Status);
        Assert.NotNull(found.DriverAcceptedAt);
        Assert.True(found.ToClientResponse().CanPay); // « Payer maintenant »
        Assert.True(OrderEvents.StatusChanged(_notifier.Changes.Last()).CanPay);
    }

    [Fact]
    public async Task Driver_acceptance_sends_a_cash_order_straight_to_preparation()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);

        var found = await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);

        Assert.Equal(OrderStatus.Preparing, found.Status);
        Assert.False(found.ToClientResponse().CanPay);
    }

    [Fact]
    public async Task Pay_now_is_never_possible_before_the_driver_accepts()
    {
        foreach (var status in Enum.GetValues<OrderStatus>().Where(s => s != OrderStatus.AwaitingPayment))
        {
            Assert.False(OrderStateMachine.CanPay(status));
        }

        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.OrangeMoney, (wine, 1)), default);

        // Sans livreur, la commande ne peut pas passer en attente de paiement.
        var driverId = await DriverIdAsync();
        var early = await Assert.ThrowsAsync<ApiException>(() => Service().AcceptByDriverAsync(order.Reference, driverId, default));
        Assert.Equal("invalid_transition", early.Code);
        Assert.Equal(OrderStatus.Placed, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
    }

    [Fact]
    public async Task A_driver_of_another_city_cannot_take_the_mission()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);

        var driverId = await DriverIdAsync(CityConfiguration.YaoundeId);
        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().AcceptByDriverAsync(order.Reference, driverId, default));

        Assert.Equal(404, error.StatusCode);
    }

    [Fact]
    public async Task Order_detail_shows_history_payment_and_delivery_steps()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        await Service(OpenNow).AcceptByStoreAsync(order.Reference, store.Id, default);
        var awaiting = (await Service(OpenNow.AddMinutes(3)).AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default)).ToClientResponse();

        Assert.Equal([OrderStatus.Placed, OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment], awaiting.History.Select(h => h.Status));
        Assert.Equal("En recherche de livreur", awaiting.History[1].Label);
        Assert.Equal(OpenNow.AddMinutes(3).UtcDateTime, awaiting.History[2].At);
        Assert.Equal(PaymentStatus.Pending, awaiting.PaymentStatus);
        Assert.Equal(DeliveryStatus.Accepted, awaiting.DeliveryStatus);
        Assert.Equal("Livreur", awaiting.Driver?.FullName); // livreur enregistré sur la commande

        var other = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        var rejected = (await Service().RejectByStoreAsync(other.Reference, store.Id, OrderRejectionReason.StoreClosed, null, default)).ToClientResponse();

        Assert.Equal([OrderStatus.Placed, OrderStatus.RejectedByStore], rejected.History.Select(h => h.Status));
        Assert.Equal(PaymentStatus.Cancelled, rejected.PaymentStatus);
        Assert.Null(rejected.DeliveryStatus);
    }

    [Fact]
    public async Task Delivery_is_pushed_to_the_client_in_real_time()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);
        await Service().TransitionAsync(order.Reference, OrderStatus.InDelivery, null, _ => true, default);

        await Service().TransitionAsync(order.Reference, OrderStatus.Delivered, null, _ => true, default);

        // Le suivi (écran 11) écoute cet événement : « Livrée » s'affiche sans attendre la relecture.
        var change = _notifier.Changes.Last();
        Assert.Equal(OrderStatus.Delivered, change.Order.Status);
        Assert.Equal(OrderStatus.InDelivery, change.Previous);
        Assert.Equal(client.Id, change.Order.ClientId);
        Assert.Equal(OrderStatus.Delivered, OrderEvents.StatusChanged(change).Status);
    }

    // ---------- Espace magasin : commandes ----------

    [Fact]
    public async Task Mark_ready_is_impossible_before_mobile_money_payment()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default); // attente du paiement

        var early = await Assert.ThrowsAsync<ApiException>(() => Service().MarkReadyAsync(order.Reference, store.Id, default));
        Assert.Equal("invalid_transition", early.Code);
        Assert.False((await StoreOrderQueries.DetailAsync(Fresh(), store.Id, order.Reference, default)).CanMarkReady);

        foreach (var step in new[] { OrderStatus.Paid, OrderStatus.Preparing })
        {
            await Service().TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        Assert.True((await StoreOrderQueries.DetailAsync(Fresh(), store.Id, order.Reference, default)).CanMarkReady);
        var ready = await Service().MarkReadyAsync(order.Reference, store.Id, default);

        Assert.Equal(OrderStatus.ReadyForPickup, ready.Status);
        var change = _notifier.Changes.Last(); // envoyé aussi au livreur (DriverId)
        Assert.Equal(OrderStatus.ReadyForPickup, change.Order.Status);
        Assert.NotNull(change.Order.Driver); // envoyé aussi au livreur
    }

    [Fact]
    public async Task A_store_cannot_mark_another_stores_order_ready_or_see_it()
    {
        var (client, store) = await SeedAsync();
        var (_, other) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default); // à préparer

        Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => Service().MarkReadyAsync(order.Reference, other.Id, default))).StatusCode);
        Assert.Equal(404, (await Assert.ThrowsAsync<ApiException>(() => StoreOrderQueries.DetailAsync(Fresh(), other.Id, order.Reference, default))).StatusCode);
    }

    [Fact]
    public async Task Store_tabs_split_new_in_progress_and_done_orders_with_counts()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 20);
        var fresh = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);
        var accepted = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().AcceptByStoreAsync(accepted.Reference, store.Id, default);
        var refused = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().RejectByStoreAsync(refused.Reference, store.Id, OrderRejectionReason.QuantityUnavailable, null, default);

        var tabNew = await StoreOrderQueries.ListAsync(Fresh(), store.Id, StoreOrderTab.New, default);
        var tabProgress = await StoreOrderQueries.ListAsync(Fresh(), store.Id, StoreOrderTab.InProgress, default);
        var tabDone = await StoreOrderQueries.ListAsync(Fresh(), store.Id, StoreOrderTab.Done, default);

        Assert.Equal(fresh.Reference, Assert.Single(tabNew.Items).Reference);
        Assert.Equal(accepted.Reference, Assert.Single(tabProgress.Items).Reference);
        Assert.Equal(refused.Reference, Assert.Single(tabDone.Items).Reference);
        Assert.Equal((1, 1), (tabNew.NewCount, tabNew.InProgressCount));

        var item = tabNew.Items[0];
        Assert.Equal(16_000, item.Amount); // articles, sans la livraison
        Assert.Equal(14_400, item.NetAmount); // après 10 % de commission
        Assert.Equal("2", item.Lines.Single().Quantity.ToString());
    }

    [Fact]
    public async Task Store_detail_shows_client_first_name_city_and_current_stock()
    {
        var (client, store) = await SeedAsync();
        await Fresh().Users.Where(u => u.Id == client.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, "Aïcha Ngono"));
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 24);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);

        var detail = await StoreOrderQueries.DetailAsync(Fresh(), store.Id, order.Reference, default);

        Assert.Equal("Aïcha N.", detail.ClientName);
        Assert.Equal("Douala", detail.CityName);
        Assert.Equal(22, detail.Order.Lines.Single().Stock); // stock actuel (2 réservées)
        Assert.True(detail.CanAccept);
        Assert.True(detail.CanReject);
        Assert.False(detail.CanMarkReady);
    }

    [Fact]
    public async Task Store_dashboard_counts_the_day_in_the_store_city_and_lists_orders_to_accept()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 10_000, stock: 20);
        var waiting = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        var sold = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);
        await Service().AcceptByStoreAsync(sold.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(sold.Reference, await DriverIdAsync(), default); // à la livraison : à préparer
        var refused = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service().RejectByStoreAsync(refused.Reference, store.Id, OrderRejectionReason.OutOfStock, null, default);

        var dashboard = await StoreOrderQueries.DashboardAsync(Fresh(), store.Id, DateTimeOffset.UtcNow, default);

        Assert.Equal(2, dashboard.OrdersToday); // la refusée ne compte pas
        Assert.Equal(1, dashboard.ToAccept);
        Assert.Equal(20_000, dashboard.SalesToday);
        Assert.Equal(18_000, dashboard.NetToday);
        Assert.Equal(waiting.Reference, Assert.Single(dashboard.ToAcceptNow).Reference);
        Assert.Equal("Douala", dashboard.CityName);
        Assert.True(dashboard.IsAcceptingOrders);
    }

    // ---------- Paiement à la livraison ----------

    [Fact]
    public async Task Cash_delivery_records_the_payment_and_adds_it_to_the_drivers_cash_to_remit()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 10);
        var driverId = await DriverIdAsync();
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 2)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        var preparing = await Service().AcceptByDriverAsync(order.Reference, driverId, default);
        Assert.Equal(OrderStatus.Preparing, preparing.Status); // jamais d'attente de paiement (écran 10)
        Assert.Equal(0, (await api.shippingVin.light.Payments.CashPayments.ForDriverAsync(Fresh(), driverId, default)).ToRemit);
        await Service().TransitionAsync(order.Reference, OrderStatus.InDelivery, null, _ => true, default);

        var delivered = await Service().ConfirmDeliveryAsync(order.Reference, driverId, Handed(17_000), default);

        Assert.Equal(OrderStatus.Delivered, delivered.Status);
        var payment = Assert.Single(await Fresh().Payments.Where(p => p.OrderId == delivered.Id).ToListAsync());
        Assert.Equal(PaymentMethod.CashOnDelivery, payment.Method);
        Assert.Equal(PaymentStatus.Paid, payment.Status);
        Assert.Equal(17_000, payment.Amount); // total : articles + livraison
        Assert.Equal("Livraison", payment.Provider);
        Assert.NotNull(payment.ConfirmedAt);
        var cash = await api.shippingVin.light.Payments.CashPayments.ForDriverAsync(Fresh(), driverId, default);
        Assert.Equal(17_000, cash.ToRemit);
        Assert.Equal(1, cash.Deliveries);
        Assert.Equal(17_000, Assert.Single(await api.shippingVin.light.Payments.CashPayments.AllDriversAsync(Fresh(), default)).ToRemit); // A3
    }

    [Fact]
    public async Task Mobile_money_delivery_adds_nothing_to_cash_to_remit()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 10);
        var driverId = await DriverIdAsync();
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, driverId, default);
        foreach (var step in new[] { OrderStatus.Paid, OrderStatus.Preparing, OrderStatus.InDelivery })
        {
            await Service().TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        await Service().ConfirmDeliveryAsync(order.Reference, driverId, Handed(), default);

        Assert.Empty(await Fresh().Payments.ToListAsync());
        Assert.Equal(0, (await api.shippingVin.light.Payments.CashPayments.ForDriverAsync(Fresh(), driverId, default)).ToRemit);
    }

    [Fact]
    public async Task Only_the_orders_driver_can_confirm_the_delivery_once_on_the_way()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 10);
        var driverId = await DriverIdAsync();
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, driverId, default);

        var early = await Assert.ThrowsAsync<ApiException>(() => Service().ConfirmDeliveryAsync(order.Reference, driverId, Handed(8_000 + 1_000), default));
        Assert.Equal("invalid_transition", early.Code); // pas encore partie du magasin
        await Service().TransitionAsync(order.Reference, OrderStatus.InDelivery, null, _ => true, default);
        var otherDriver = await DriverIdAsync();
        var stranger = await Assert.ThrowsAsync<ApiException>(() => Service().ConfirmDeliveryAsync(order.Reference, otherDriver, Handed(8_000 + 1_000), default));
        Assert.Equal(404, stranger.StatusCode);
        Assert.Empty(await Fresh().Payments.ToListAsync());
    }

    [Fact]
    public async Task The_mission_tells_the_driver_how_much_cash_to_collect()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 10);
        var cash = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 3)), default);
        var momo = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);

        await Service().AcceptByStoreAsync(cash.Reference, store.Id, default);
        var cashMission = _notifier.Changes.Last();
        await Service().AcceptByStoreAsync(momo.Reference, store.Id, default);
        var momoMission = _notifier.Changes.Last();

        // « À encaisser 25 000 F » pour la mission à la livraison ; rien pour Mobile Money (payé avant le départ).
        Assert.Equal(25_000, OrderStateMachine.CashToCollect(cashMission.Order));
        Assert.Equal(0, OrderStateMachine.CashToCollect(momoMission.Order));
    }

    // ---------- Changement du moyen de paiement ----------

    [Fact]
    public async Task Switching_to_cash_while_awaiting_payment_starts_the_preparation()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);

        var changed = await Service().ChangePaymentMethodAsync(order.Reference, client.Id, PaymentMethod.CashOnDelivery, default);

        Assert.Equal(PaymentMethod.CashOnDelivery, changed.PaymentMethod);
        Assert.Equal(OrderStatus.Preparing, changed.Status);
        Assert.Equal(OrderStatus.AwaitingPayment, _notifier.Changes.Last().Previous);
    }

    [Fact]
    public async Task Switching_from_cash_to_mobile_money_before_the_driver_keeps_the_status()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);

        var changed = await Service().ChangePaymentMethodAsync(order.Reference, client.Id, PaymentMethod.OrangeMoney, default);
        Assert.Equal(OrderStatus.AcceptedByStore, changed.Status);

        var found = await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);
        Assert.Equal(OrderStatus.AwaitingPayment, found.Status); // le livreur accepte : paiement demandé
    }

    [Fact]
    public async Task Payment_method_cannot_change_once_paid_or_in_preparation()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.CashOnDelivery, (wine, 1)), default);
        await Service().AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service().AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default); // en préparation

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().ChangePaymentMethodAsync(order.Reference, client.Id, PaymentMethod.MtnMobileMoney, default));

        Assert.Equal(409, error.StatusCode);
        Assert.Equal("payment_method_locked", error.Code);
    }

    [Fact]
    public async Task Payment_method_of_another_clients_order_is_not_found()
    {
        var (client, store) = await SeedAsync();
        var stranger = await AddClientAsync(CityConfiguration.DoualaId);
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);

        var error = await Assert.ThrowsAsync<ApiException>(() =>
            Service().ChangePaymentMethodAsync(order.Reference, stranger.Id, PaymentMethod.MtnMobileMoney, default));

        Assert.Equal(404, error.StatusCode);
    }

    // ---------- Expirations ----------

    [Fact]
    public async Task An_order_without_store_answer_expires_after_the_delay_and_the_stock_comes_back()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 2)), default);
        var createdAt = await BackdateAsync(order.Reference);

        Assert.Equal(0, await Service(At(createdAt, minutes: 9)).ExpireDueAsync(default)); // délai : 10 min (paramètres)
        Assert.Equal(3, await StockOf(wine));

        Assert.Equal(1, await Service(At(createdAt, minutes: 10)).ExpireDueAsync(default));

        Assert.Equal(OrderStatus.Expired, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
        Assert.Equal(5, await StockOf(wine));
        var change = _notifier.Changes.Last();
        Assert.Equal(OrderService.StoreTimeoutReason, change.Reason);
        Assert.True(OrderEvents.StatusChanged(change).SuggestOrderElsewhere); // « Commander ailleurs »
    }

    [Fact]
    public async Task An_order_without_driver_expires_after_the_driver_search_delay()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, (wine, 1)), default);
        await Service(OpenNow).AcceptByStoreAsync(order.Reference, store.Id, default); // StoreAcceptedAt = OpenNow

        Assert.Equal(0, await Service(OpenNow.AddMinutes(14)).ExpireDueAsync(default)); // délai : 15 min
        Assert.Equal(1, await Service(OpenNow.AddMinutes(15)).ExpireDueAsync(default));

        Assert.Equal(OrderStatus.Expired, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
        Assert.Equal(5, await StockOf(wine));
        Assert.Equal(OrderService.DriverTimeoutReason, _notifier.Changes.Last().Reason);
    }

    [Fact]
    public async Task An_unpaid_order_is_cancelled_15_minutes_after_the_driver_accepted()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        await Service(OpenNow).AcceptByStoreAsync(order.Reference, store.Id, default);
        await Service(OpenNow.AddMinutes(2)).AcceptByDriverAsync(order.Reference, await DriverIdAsync(), default);

        Assert.Equal(0, await Service(OpenNow.AddMinutes(16)).ExpireDueAsync(default));
        Assert.Equal(1, await Service(OpenNow.AddMinutes(17)).ExpireDueAsync(default));

        Assert.Equal(OrderStatus.Cancelled, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
        Assert.Equal(5, await StockOf(wine));
        var change = _notifier.Changes.Last();
        Assert.Equal(OrderService.PaymentTimeoutReason, change.Reason);
        Assert.True(OrderEvents.StatusChanged(change).SuggestOrderElsewhere);
    }

    [Fact]
    public async Task Paid_or_answered_orders_never_expire()
    {
        var (client, store) = await SeedAsync();
        var wine = await AddProductAsync(store, "Rosé d'Anjou", price: 8_000, stock: 5);
        var order = await Service().CreateAsync(client.Id, Request(store, PaymentMethod.MtnMobileMoney, (wine, 1)), default);
        foreach (var step in new[] { OrderStatus.AcceptedByStore, OrderStatus.AwaitingPayment, OrderStatus.Paid })
        {
            await Service(OpenNow).TransitionAsync(order.Reference, step, null, _ => true, default);
        }

        Assert.Equal(0, await Service(OpenNow.AddDays(1)).ExpireDueAsync(default));
        Assert.Equal(OrderStatus.Paid, (await Fresh().Orders.SingleAsync(o => o.Reference == order.Reference)).Status);
    }

    [Fact]
    public void Commission_is_rounded_to_the_franc()
    {
        Assert.Equal(1_235, OrderService.CommissionOf(12_345, 10m)); // 1 234,5 → 1 235 (demi au-dessus)
        Assert.Equal(0, OrderService.CommissionOf(12_345, 0m));
        Assert.Equal(926, OrderService.CommissionOf(12_345, 7.5m)); // 925,875
    }

    // ---------- Outils ----------

    private SqliteAppDbContext NewContext()
    {
        var connection = new SqliteConnection($"Data Source={_path};Default Timeout=30");
        connection.Open();
        _connections.Add(connection);
        SqliteFunctionsInterceptor.Register(connection);
        var context = new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(connection)
            .UseSnakeCaseNamingConvention()
            .Options);
        _contexts.Add(context);
        return context;
    }

    private SqliteAppDbContext Fresh() => NewContext();

    /// <summary>Date de création fixée à <see cref="OpenNow"/> (sinon : horloge réelle).</summary>
    private async Task<DateTimeOffset> BackdateAsync(string reference)
    {
        var at = OpenNow.UtcDateTime;
        await Fresh().Orders.Where(o => o.Reference == reference).ExecuteUpdateAsync(s => s.SetProperty(o => o.CreatedAt, at));
        return OpenNow;
    }

    private static DateTimeOffset At(DateTimeOffset start, int minutes) => start.AddMinutes(minutes);

    private OrderService Service(DateTimeOffset? now = null)
    {
        var db = NewContext();
        return new OrderService(
            db,
            new SettingsService(db, new MemoryCache(new MemoryCacheOptions())),
            new FixedTime(now ?? OpenNow),
            Options.Create(new PhoneOptions()),
            _notifier,
            NullLogger<OrderService>.Instance);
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

    private async Task<(AppUser Client, Store Store)> SeedAsync(
        Guid? clientCity = default,
        StoreStatus storeStatus = StoreStatus.Active,
        bool acceptingOrders = true)
    {
        var client = await AddClientAsync(clientCity == default ? CityConfiguration.DoualaId : clientCity);
        var owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" };
        var store = new Store
        {
            Owner = owner,
            Name = "Cave " + Random.Shared.Next(1000, 9999),
            PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999),
            Address = "Akwa, Douala",
            CityId = CityConfiguration.DoualaId,
            Status = storeStatus,
            IsAcceptingOrders = acceptingOrders,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        _db.Stores.Add(store);
        await _db.SaveChangesAsync();
        return (client, store);
    }

    /// <summary>Livreur de Douala (compte réel : DriverId est une clé étrangère).</summary>
    /// <summary>Livreur validé et disponible (Douala par défaut) : renvoie Driver.Id.</summary>
    private async Task<Guid> DriverIdAsync(Guid? cityId = null, DriverStatus status = DriverStatus.Active, bool available = true)
    {
        var user = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Livreur", PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999) };
        var driver = new api.shippingVin.light.Drivers.Driver
        {
            User = user, CityId = cityId ?? CityConfiguration.DoualaId, Vehicle = VehicleType.Motorbike, Status = status, IsAvailable = available,
        };
        _db.Drivers.Add(driver);
        await _db.SaveChangesAsync();
        return driver.Id;
    }

    private async Task<AppUser> AddClientAsync(Guid? cityId)
    {
        var client = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Client", CityId = cityId };
        _db.Users.Add(client);
        await _db.SaveChangesAsync();
        return client;
    }

    private async Task<Product> AddProductAsync(Store store, string name, decimal price, int stock, decimal? promoPrice = null, bool active = true)
    {
        var product = new Product
        {
            StoreId = store.Id,
            CategoryId = await _db.Categories.Select(c => c.Id).FirstAsync(),
            Name = name,
            Price = price,
            PromoPrice = promoPrice,
            Stock = stock,
            IsActive = active,
        };
        _db.Products.Add(product);
        await _db.SaveChangesAsync();
        return product;
    }

    private Task<int> StockOf(Product product) =>
        Fresh().Products.Where(p => p.Id == product.Id).Select(p => p.Stock).SingleAsync();

    /// <summary>« Confirmer la remise » : pièce vérifiée (CNI) ; espèces encaissées si un montant est donné.</summary>
    private static shared.shippingVin.light.Contracts.Drivers.DeliverMissionRequest Handed(decimal? cash = null) =>
        new(true, IdDocumentType.NationalIdCard, cash is not null, cash);

    private static CreateOrderRequest Request(Store store, params (Product Product, int Quantity)[] lines) =>
        Request(store, PaymentMethod.CashOnDelivery, lines);

    private static CreateOrderRequest Request(Store store, PaymentMethod method, params (Product Product, int Quantity)[] lines) => new(
        store.Id,
        lines.Select(l => new OrderLineRequest(l.Product.Id, l.Quantity)).ToList(),
        method,
        new DeliveryAddressRequest(4.0511, 9.7679, "Face pharmacie du Rond-point", "690000099"));

    private sealed class RecordingNotifier : IOrderNotifier
    {
        public List<OrderChange> Changes { get; } = [];

        public Task NotifyAsync(OrderChange change, CancellationToken cancellationToken)
        {
            lock (Changes)
            {
                Changes.Add(change);
            }

            return Task.CompletedTask;
        }

        public Task NotifyPaymentAsync(Guid clientId, shared.shippingVin.light.Contracts.Payments.PaymentStatusChangedEvent payment, CancellationToken cancellationToken) =>
            Task.CompletedTask;

        public Task AlertAdminsAsync(shared.shippingVin.light.Contracts.Payments.PaymentAlertEvent alert, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
