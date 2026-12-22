using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Products;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Création et changements d'état des commandes. Tout se fait dans une transaction :
/// - création : contrôles, calculs à partir des prix en base, réservation du stock, référence, historique ;
/// - transition : machine à états, horodatage, retour du stock (refus, annulation, expiration), historique.
/// </summary>
public sealed class OrderService(
    AppDbContext db,
    ISettingsService settings,
    TimeProvider time,
    IOptions<PhoneOptions> phoneOptions,
    ILogger<OrderService> logger)
{
    public const int MaxLines = 50;
    public const int MaxQuantityPerLine = 99;

    public async Task<Order> CreateAsync(Guid clientId, CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var platform = await settings.GetAsync(cancellationToken);
        if (!platform.IsEnabled(request.PaymentMethod))
        {
            throw ApiException.BadRequest("Ce moyen de paiement n'est pas disponible pour le moment. Choisissez-en un autre.", "payment_method_disabled");
        }

        if (!PhoneNumbers.TryNormalize(request.Delivery.Phone, phoneOptions.Value.DefaultCountryCode, out var phone))
        {
            throw ApiException.BadRequest("Le téléphone de contact n'est pas valide.", "invalid_phone");
        }

        // Même produit sur plusieurs lignes : quantités additionnées.
        var quantities = request.Lines
            .GroupBy(l => l.ProductId)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));

        var strategy = db.Database.CreateExecutionStrategy();
        var order = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear(); // nouvel essai après une erreur réseau : on repart de zéro
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var clientCityId = await db.Users.Where(u => u.Id == clientId).Select(u => u.CityId).SingleAsync(cancellationToken)
                ?? throw ApiException.BadRequest("Choisissez d'abord votre ville.", "city_required");

            var store = await LoadOrderableStoreAsync(request.StoreId, clientCityId, request.Delivery, cancellationToken);
            var products = await LoadProductsAsync(store.Id, quantities, cancellationToken);

            var order = new Order
            {
                ClientId = clientId,
                StoreId = store.Id,
                Status = OrderStatus.Placed,
                PaymentMethod = request.PaymentMethod,
                DeliveryFee = store.City.DeliveryFee,
                CommissionPercent = platform.CommissionPercent,
                DeliveryLatitude = request.Delivery.Latitude,
                DeliveryLongitude = request.Delivery.Longitude,
                DeliveryLandmark = string.IsNullOrWhiteSpace(request.Delivery.Landmark) ? null : request.Delivery.Landmark.Trim(),
                DeliveryPhone = phone,
            };

            foreach (var product in products)
            {
                var quantity = quantities[product.Id];
                await ReserveStockAsync(product, quantity, cancellationToken);

                var unitPrice = product.PromoPrice ?? product.Price; // prix en base, jamais celui du client
                order.Lines.Add(new OrderLine
                {
                    OrderId = order.Id,
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPrice = unitPrice,
                    Quantity = quantity,
                    LineTotal = unitPrice * quantity,
                });
            }

            order.Subtotal = order.Lines.Sum(l => l.LineTotal);
            order.Total = order.Subtotal + order.DeliveryFee;
            order.CommissionAmount = CommissionOf(order.Subtotal, order.CommissionPercent);
            order.Reference = await NextReferenceAsync(cancellationToken);
            order.History.Add(Change(order, null, OrderStatus.Placed, clientId, null));

            db.Orders.Add(order);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return order;
        });

        logger.OrderCreated(order.Id, clientId, order.StoreId, order.Total);
        return order;
    }

    /// <summary>
    /// Fait passer la commande à <paramref name="to"/> si la machine à états l'autorise (sinon 409).
    /// <paramref name="isVisibleTo"/> : la commande appartient-elle à l'appelant ? Sinon 404 (on ne révèle pas son existence).
    /// </summary>
    public async Task<Order> TransitionAsync(
        Guid orderId,
        OrderStatus to,
        Guid? byUserId,
        string? reason,
        Func<Order, bool> isVisibleTo,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var order = await db.Orders.Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == orderId, cancellationToken);
            if (order is null || !isVisibleTo(order))
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = order.Status;
            OrderStateMachine.EnsureCanTransition(from, to, order.PaymentMethod);

            var now = time.GetUtcNow().UtcDateTime;
            order.Status = to;
            reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            switch (to)
            {
                case OrderStatus.AcceptedByStore:
                    order.StoreAcceptedAt = now;
                    break;
                case OrderStatus.AwaitingPayment:
                case OrderStatus.Preparing when from == OrderStatus.AcceptedByStore: // livreur trouvé (paiement à la livraison)
                    order.DriverAcceptedAt = now;
                    break;
                case OrderStatus.Paid:
                    order.PaidAt = now;
                    break;
                case OrderStatus.Delivered:
                    order.DeliveredAt = now;
                    order.PaidAt ??= now; // paiement à la livraison : encaissé à la remise
                    break;
                case OrderStatus.RejectedByStore:
                    order.RejectionReason = reason;
                    break;
            }

            if (OrderStateMachine.ReleasesStock(to))
            {
                foreach (var line in order.Lines)
                {
                    await db.Products.Where(p => p.Id == line.ProductId).ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.Stock, p => p.Stock + line.Quantity)
                        .SetProperty(p => p.UpdatedAt, now), cancellationToken);
                }
            }

            db.OrderStatusChanges.Add(Change(order, from, to, byUserId, reason));
            await db.SaveChangesAsync(cancellationToken); // Version : échoue si la commande a changé entre-temps
            await transaction.CommitAsync(cancellationToken);
            return order;
        });
    }

    /// <summary>
    /// « Me localiser » après la commande (écran 11b) : remplace la position et le repère tant que le livreur
    /// n'est pas parti avec la commande. Position hors de la zone de la ville du magasin : 400.
    /// </summary>
    public async Task<Order> UpdateDeliveryLocationAsync(
        Guid orderId, Guid clientId, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .Include(o => o.Store).ThenInclude(s => s.City)
            .SingleOrDefaultAsync(o => o.Id == orderId && o.ClientId == clientId, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");

        if (!OrderStateMachine.CanChangeDeliveryLocation(order.Status))
        {
            throw ApiException.Conflict("Le livreur est déjà en route : l'adresse ne peut plus changer. Appelez-le si besoin.", "location_locked");
        }

        EnsureInZone(order.Store.City, request.Latitude, request.Longitude);
        order.DeliveryLatitude = request.Latitude;
        order.DeliveryLongitude = request.Longitude;
        order.DeliveryLandmark = string.IsNullOrWhiteSpace(request.Landmark) ? null : request.Landmark.Trim();

        await db.SaveChangesAsync(cancellationToken); // Version : 409 si la commande a changé entre-temps
        return order;
    }

    /// <summary>Commission sur le sous-total (pas sur les frais de livraison), arrondie au franc.</summary>
    public static decimal CommissionOf(decimal subtotal, decimal percent) =>
        Math.Round(subtotal * percent / 100m, 0, MidpointRounding.AwayFromZero);

    private async Task<Store> LoadOrderableStoreAsync(
        Guid storeId, Guid clientCityId, DeliveryAddressRequest delivery, CancellationToken cancellationToken)
    {
        var store = await db.Stores.AsNoTracking()
            .Include(s => s.City)
            .Include(s => s.OpeningHours)
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null || store.Status != StoreStatus.Active)
        {
            throw ApiException.BadRequest("Ce magasin n'accepte pas de commandes.", "store_unavailable");
        }

        if (store.CityId != clientCityId)
        {
            throw ApiException.BadRequest("Ce magasin ne livre pas dans votre ville.", "store_other_city");
        }

        EnsureInZone(store.City, delivery.Latitude, delivery.Longitude);

        if (!store.OpenStatus(time.GetUtcNow()).IsOpenNow)
        {
            throw ApiException.BadRequest("Ce magasin est fermé pour le moment : impossible de commander.", "store_closed");
        }

        return store;
    }

    private static void EnsureInZone(Cities.City city, double? latitude, double? longitude)
    {
        if (latitude is { } lat && longitude is { } lng && !city.ContainsPosition(lat, lng))
        {
            throw ApiException.BadRequest(
                $"Cette position est hors de la zone de livraison de {city.Name}. Vérifiez votre position ou indiquez seulement des précisions.",
                "address_out_of_zone");
        }
    }

    private async Task<List<Product>> LoadProductsAsync(Guid storeId, IReadOnlyDictionary<Guid, int> quantities, CancellationToken cancellationToken)
    {
        var ids = quantities.Keys.ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id) && p.StoreId == storeId && p.IsActive)
            .ToListAsync(cancellationToken);

        if (products.Count != ids.Count)
        {
            throw ApiException.BadRequest(
                "Un produit de votre panier n'est plus disponible dans ce magasin. Mettez votre panier à jour.",
                "product_unavailable");
        }

        // Ordre stable des lignes et des verrous (évite les interblocages entre deux commandes des mêmes produits).
        return products.OrderBy(p => p.Id).ToList();
    }

    /// <summary>
    /// Décrément atomique et conditionnel : « stock = stock - q seulement si stock >= q ».
    /// Deux clients qui prennent la dernière bouteille en même temps : la base n'en sert qu'un ; l'autre reçoit 409.
    /// </summary>
    private async Task ReserveStockAsync(Product product, int quantity, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var reserved = await db.Products
            .Where(p => p.Id == product.Id && p.Stock >= quantity)
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.Stock, p => p.Stock - quantity)
                .SetProperty(p => p.UpdatedAt, now), cancellationToken);

        if (reserved == 0)
        {
            var left = await db.Products.Where(p => p.Id == product.Id).Select(p => p.Stock).SingleAsync(cancellationToken);
            throw ApiException.Conflict(
                left == 0
                    ? $"« {product.Name} » vient d'être épuisé."
                    : $"Stock insuffisant pour « {product.Name} » : il en reste {left}.",
                "out_of_stock");
        }
    }

    private async Task<string> NextReferenceAsync(CancellationToken cancellationToken)
    {
        long number;
        if (db.Database.IsNpgsql())
        {
            number = await db.Database
                .SqlQueryRaw<long>($"SELECT nextval('{OrderConfiguration.ReferenceSequence}') AS \"Value\"")
                .SingleAsync(cancellationToken);
        }
        else
        {
            // SQLite (développement) : pas de séquence ; les écritures y sont sérialisées par la transaction.
            number = await db.Database
                .SqlQueryRaw<long>(
                    $"SELECT COALESCE(MAX(CAST(substr(reference, 4) AS INTEGER)), {OrderConfiguration.FirstReferenceNumber - 1}) + 1 AS \"Value\" FROM orders")
                .SingleAsync(cancellationToken);
        }

        return $"BX-{number}";
    }

    private OrderStatusChange Change(Order order, OrderStatus? from, OrderStatus to, Guid? byUserId, string? reason) => new()
    {
        OrderId = order.Id,
        FromStatus = from,
        ToStatus = to,
        ByUserId = byUserId,
        Reason = reason,
        At = time.GetUtcNow().UtcDateTime,
    };
}
