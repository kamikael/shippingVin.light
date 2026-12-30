using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Claims;
using System.Text;
using api.shippingVin.light.Auth;
using api.shippingVin.light.Cities;
using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Products;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Payments;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Realtime;

namespace api.shippingVin.light.Tests.Realtime;

/// <summary>
/// Hub des commandes de bout en bout : un vrai serveur SignalR (Kestrel, JWT dans l'URL) et de vrais clients
/// <see cref="OrderHubClient"/> (ceux de l'app et du back-office).
/// </summary>
public sealed class OrdersHubTests : IAsyncLifetime
{
    private static readonly SymmetricSecurityKey Key = new(Encoding.UTF8.GetBytes("clé-de-test-du-hub-des-commandes-32+"));
    private static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(700);

    private readonly string _path = Path.Combine(Path.GetTempPath(), $"hub-{Guid.NewGuid():N}.db");
    private readonly List<IAsyncDisposable> _toDispose = [];
    private readonly ConcurrentBag<SqliteConnection> _connections = [];
    private readonly int _port = FreePort();
    private WebApplication? _server;

    private Guid _clientA;
    private Guid _clientB;
    private Order _orderA = null!;
    private Order _orderB = null!;

    public async Task InitializeAsync()
    {
        await using var db = NewContext();
        await db.Database.MigrateAsync();
        _clientA = await AddUserAsync(db, "Client A");
        _clientB = await AddUserAsync(db, "Client B");
        _orderA = await AddOrderAsync(db, _clientA);
        _orderB = await AddOrderAsync(db, _clientB);
        _server = await StartServerAsync();
    }

    public async Task DisposeAsync()
    {
        foreach (var item in Enumerable.Reverse(_toDispose))
        {
            await item.DisposeAsync();
        }

        if (_server is not null)
        {
            await _server.DisposeAsync();
        }

        foreach (var connection in _connections)
        {
            await connection.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        File.Delete(_path);
    }

    [Fact]
    public async Task Only_the_right_client_receives_the_status_change()
    {
        var (a, receivedByA) = await ConnectAsync(_clientA);
        var (b, receivedByB) = await ConnectAsync(_clientB);
        await a.JoinOrderAsync(_orderA.Reference);
        await b.JoinOrderAsync(_orderB.Reference);

        await NotifyAsync(_orderA, OrderStatus.AcceptedByStore);

        var received = await NextAsync(receivedByA);
        Assert.Equal(_orderA.Reference, received.Reference);
        Assert.Equal(OrderStatus.AcceptedByStore, received.Status);
        await Task.Delay(Quiet);
        Assert.Empty(receivedByB);
    }

    [Fact]
    public async Task A_client_cannot_join_the_group_of_an_order_that_is_not_his()
    {
        var (b, receivedByB) = await ConnectAsync(_clientB);
        var (storeAccount, _) = await ConnectAsync(Guid.NewGuid(), AppRoles.Store); // gérant d'aucun magasin

        var refused = await Assert.ThrowsAsync<HubException>(() => b.JoinOrderAsync(_orderA.Reference));
        Assert.Contains("Commande introuvable", refused.Message);
        await Assert.ThrowsAsync<HubException>(() => storeAccount.JoinOrderAsync(_orderA.Reference));
        await Assert.ThrowsAsync<HubException>(() => b.JoinOrderAsync("BX-0000")); // inexistante : même réponse

        await NotifyAsync(_orderA, OrderStatus.AcceptedByStore);
        await Task.Delay(Quiet);
        Assert.Empty(receivedByB);
    }

    [Fact]
    public async Task An_admin_receives_every_order_change_without_joining_it()
    {
        var (admin, receivedByAdmin) = await ConnectAsync(Guid.NewGuid(), AppRoles.Admin); // page A4 ouverte

        await NotifyAsync(_orderA, OrderStatus.AcceptedByStore);
        await NotifyAsync(_orderB, OrderStatus.RejectedByStore);

        var first = await NextAsync(receivedByAdmin);
        var second = await NextAsync(receivedByAdmin);
        Assert.Equal(new[] { _orderA.Reference, _orderB.Reference }.Order(), new[] { first.Reference, second.Reference }.Order());
        Assert.True(admin.IsConnected);
    }

    [Fact]
    public async Task The_store_and_an_admin_may_follow_the_order()
    {
        await using var db = NewContext();
        var storeOwner = await db.Stores.Where(s => s.Id == _orderA.StoreId).Select(s => s.OwnerId).SingleAsync();
        var (store, _) = await ConnectAsync(storeOwner, AppRoles.Store);
        var (admin, _) = await ConnectAsync(Guid.NewGuid(), AppRoles.Admin);

        await store.JoinOrderAsync(_orderA.Reference);
        await admin.JoinOrderAsync(_orderA.Reference);
    }

    [Fact]
    public async Task After_a_network_cut_the_client_reconnects_rejoins_its_order_and_is_told_to_reload()
    {
        var (a, receivedByA) = await ConnectAsync(_clientA);
        await a.JoinOrderAsync(_orderA.Reference);
        var reconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        a.Reconnected += (_, _) => reconnected.TrySetResult();

        // Coupure : le serveur s'arrête puis revient sur la même adresse.
        await _server!.StopAsync();
        await _server.DisposeAsync();
        _server = await StartServerAsync();

        await reconnected.Task.WaitAsync(TimeSpan.FromSeconds(20)); // l'écran relit alors l'état actuel
        await NotifyAsync(_orderA, OrderStatus.Expired);
        var received = await NextAsync(receivedByA);
        Assert.Equal(OrderStatus.Expired, received.Status); // groupe de la commande rejoint à nouveau
    }

    [Fact]
    public async Task A_mission_taken_disappears_for_the_other_drivers_within_five_seconds()
    {
        var other = Guid.NewGuid();
        var stranger = Guid.NewGuid(); // livreur d'une autre ville (pas dans la liste calculée par OrderService)
        var (otherClient, _) = await ConnectAsync(other, AppRoles.Driver);
        var (strangerClient, _) = await ConnectAsync(stranger, AppRoles.Driver);
        var withdrawn = new ConcurrentQueue<MissionWithdrawnEvent>();
        var strangerWithdrawn = new ConcurrentQueue<MissionWithdrawnEvent>();
        otherClient.MissionWithdrawn += (_, e) => withdrawn.Enqueue(e);
        strangerClient.MissionWithdrawn += (_, e) => strangerWithdrawn.Enqueue(e);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        _orderA.Status = OrderStatus.AwaitingPayment; // un livreur vient d'accepter
        var notifier = new SignalROrderNotifier(_server!.Services.GetRequiredService<IHubContext<OrdersHub>>(), NullLogger<SignalROrderNotifier>.Instance);
        await notifier.NotifyAsync(new OrderChange(_orderA, OrderStatus.AcceptedByStore, null, _orderA.StoreId, "Cave test", "Akwa",
            CityConfiguration.DoualaId, DateTime.UtcNow, MissionDriverUserIds: [other]), default);

        while (withdrawn.IsEmpty && clock.Elapsed < TimeSpan.FromSeconds(5))
        {
            await Task.Delay(20);
        }

        Assert.True(withdrawn.TryDequeue(out var e), "mission non retirée en 5 s");
        Assert.Equal(_orderA.Reference, e.Reference);
        await Task.Delay(Quiet);
        Assert.Empty(strangerWithdrawn);
    }

    // ---------- Outils ----------

    private async Task<(OrderHubClient Client, ConcurrentQueue<OrderStatusChangedEvent> Received)> ConnectAsync(Guid userId, string role = AppRoles.Client)
    {
        var token = Token(userId, role);
        var client = new OrderHubClient($"http://127.0.0.1:{_port}", () => Task.FromResult<string?>(token),
            retryDelays: [TimeSpan.FromMilliseconds(200)]);
        _toDispose.Add(client);
        var received = new ConcurrentQueue<OrderStatusChangedEvent>();
        client.StatusChanged += (_, e) => received.Enqueue(e);
        Assert.True(await client.EnsureConnectedAsync());
        return (client, received);
    }

    private static async Task<OrderStatusChangedEvent> NextAsync(ConcurrentQueue<OrderStatusChangedEvent> queue)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (queue.TryDequeue(out var e))
            {
                return e;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("Aucun événement reçu.");
    }

    private Task NotifyAsync(Order order, OrderStatus status)
    {
        order.Status = status;
        var notifier = new SignalROrderNotifier(_server!.Services.GetRequiredService<IHubContext<OrdersHub>>(), NullLogger<SignalROrderNotifier>.Instance);
        return notifier.NotifyAsync(new OrderChange(order, OrderStatus.Placed, null, order.StoreId, "Cave test", "Akwa", CityConfiguration.DoualaId, DateTime.UtcNow), default);
    }

    private async Task<WebApplication> StartServerAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls($"http://127.0.0.1:{_port}");
        builder.Logging.ClearProviders();
        builder.Services.AddSignalR();
        builder.Services.AddScoped<AppDbContext>(_ => NewContext());
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                IssuerSigningKey = Key,
                ValidateIssuer = false,
                ValidateAudience = false,
                NameClaimType = AuthClaims.Name,
                RoleClaimType = AuthClaims.Role,
            };
            options.Events = new JwtBearerEvents { OnMessageReceived = OrdersHub.ReadTokenFromQuery }; // comme l'API
        });
        builder.Services.AddAuthorization();

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapHub<OrdersHub>(HubEvents.HubPath);
        await app.StartAsync();
        return app;
    }

    private static string Token(Guid userId, string role) => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
    {
        Subject = new ClaimsIdentity([new Claim(AuthClaims.Subject, userId.ToString()), new Claim(AuthClaims.Role, role)]),
        Expires = DateTime.UtcNow.AddHours(1),
        SigningCredentials = new SigningCredentials(Key, SecurityAlgorithms.HmacSha256),
    });

    private SqliteAppDbContext NewContext()
    {
        var connection = new SqliteConnection($"Data Source={_path};Default Timeout=30");
        connection.Open();
        _connections.Add(connection);
        SqliteFunctionsInterceptor.Register(connection);
        return new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(connection).UseSnakeCaseNamingConvention().Options);
    }

    private static async Task<Guid> AddUserAsync(AppDbContext db, string name)
    {
        var user = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = name, CityId = CityConfiguration.DoualaId };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    private static async Task<Order> AddOrderAsync(AppDbContext db, Guid clientId)
    {
        var store = new Store
        {
            Owner = new AppUser { UserName = Guid.NewGuid().ToString("N"), FullName = "Gérant" },
            Name = "Cave test", PhoneNumber = "+2376" + Random.Shared.Next(10000000, 99999999), Address = "Akwa, Douala",
            CityId = CityConfiguration.DoualaId, Status = StoreStatus.Active, IsAcceptingOrders = true,
            OpeningHours = StoreMapping.DefaultOpeningHours(),
        };
        db.Stores.Add(store);
        await db.SaveChangesAsync();
        var product = new Product
        {
            StoreId = store.Id, CategoryId = await db.Categories.Select(c => c.Id).FirstAsync(),
            Name = "Rosé", Price = 8_000, Stock = 10, IsActive = true,
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        var reference = $"BX-{Random.Shared.Next(2000, 9999)}";
        var order = new Order
        {
            Reference = reference, ClientId = clientId, StoreId = store.Id, PaymentMethod = PaymentMethod.CashOnDelivery,
            Subtotal = 8_000, DeliveryFee = 1_000, Total = 9_000, CommissionPercent = 10, CommissionAmount = 800, DeliveryPhone = "+237690000099",
            Lines = [new OrderLine { ProductId = product.Id, ProductName = "Rosé", UnitPrice = 8_000, Quantity = 1, LineTotal = 8_000 }],
        };
        db.Orders.Add(order);
        await db.SaveChangesAsync();
        return order;
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
