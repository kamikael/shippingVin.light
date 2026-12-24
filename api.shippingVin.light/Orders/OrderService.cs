using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Products;
using api.shippingVin.light.Realtime;
using api.shippingVin.light.Settings;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Création et changements d'état des commandes. Une commande = les lignes <see cref="Order"/> d'un même panier
/// (même référence), toujours modifiées ensemble, dans une transaction :
/// - création : contrôles, calculs à partir des prix en base, réservation du stock, référence commune ;
/// - transition : machine à états, horodatage, retour du stock (refus, annulation, expiration).
/// </summary>
public sealed class OrderService(
    AppDbContext db,
    ISettingsService settings,
    TimeProvider time,
    IOptions<PhoneOptions> phoneOptions,
    IOrderNotifier notifier,
    ILogger<OrderService> logger)
{
    public const int MaxLines = OrderLimits.MaxLines;
    public const int MaxQuantityPerLine = OrderLimits.MaxQuantityPerLine;

    public async Task<OrderGroup> CreateAsync(Guid clientId, CreateOrderRequest request, CancellationToken cancellationToken)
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
        var group = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear(); // nouvel essai après une erreur réseau : on repart de zéro
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var store = await LoadOrderableStoreAsync(request.StoreId, request.Delivery, cancellationToken);
            var products = await LoadProductsAsync(store.Id, quantities, cancellationToken);
            var reference = await NextReferenceAsync(cancellationToken);
            var landmark = string.IsNullOrWhiteSpace(request.Delivery.Landmark) ? null : request.Delivery.Landmark.Trim();

            var rows = new List<Order>();
            foreach (var product in products)
            {
                var quantity = quantities[product.Id];
                await ReserveStockAsync(product, quantity, cancellationToken);

                var unitPrice = product.PromoPrice ?? product.Price; // prix en base, jamais celui du client
                var total = unitPrice * quantity;
                rows.Add(new Order
                {
                    Reference = reference,
                    ClientId = clientId,
                    ProductId = product.Id,
                    ProductName = product.Name,
                    UnitPrice = unitPrice,
                    Quantity = quantity,
                    Total = total,
                    Status = OrderStatus.Placed,
                    PaymentMethod = request.PaymentMethod,
                    DeliveryFee = store.City.DeliveryFee, // livraison dans la ville du magasin
                    CommissionPercent = platform.CommissionPercent,
                    CommissionAmount = CommissionOf(total, platform.CommissionPercent),
                    DeliveryLatitude = request.Delivery.Latitude,
                    DeliveryLongitude = request.Delivery.Longitude,
                    DeliveryLandmark = landmark,
                    DeliveryPhone = phone,
                });
            }

            db.Orders.AddRange(rows);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (Group: new OrderGroup(rows), Store: store);
        });

        logger.OrderCreated(group.Group.Reference, clientId, request.StoreId, group.Group.Total);
        await notifier.NotifyAsync(new OrderChange(group.Group, null, null, group.Store.Id, group.Store.Name, group.Store.Address,
            group.Store.CityId, time.GetUtcNow().UtcDateTime), cancellationToken);
        return group.Group;
    }

    /// <summary>Délai pour payer (Mobile Money) une fois le magasin et le livreur d'accord ; ensuite : annulée.</summary>
    public static readonly TimeSpan PaymentTimeout = TimeSpan.FromMinutes(15);

    public const string StoreTimeoutReason = "Le magasin n'a pas répondu à temps. Votre commande a expiré et rien ne vous a été facturé.";
    public const string DriverTimeoutReason = "Aucun livreur n'était disponible à temps. Votre commande a expiré et rien ne vous a été facturé.";
    public const string PaymentTimeoutReason = "Le paiement n'a pas été fait dans les 15 minutes : la commande est annulée.";

    /// <summary>
    /// Fait passer toutes les lignes de la commande <paramref name="reference"/> à <paramref name="to"/> si la machine à
    /// états l'autorise (sinon 409). <paramref name="isVisibleTo"/> : la commande appartient-elle à l'appelant ?
    /// Sinon 404 (on ne révèle pas son existence).
    /// </summary>
    public Task<OrderGroup> TransitionAsync(
        string reference,
        OrderStatus to,
        string? reason,
        Func<OrderGroup, bool> isVisibleTo,
        CancellationToken cancellationToken) =>
        TransitionCoreAsync(reference, _ => to, reason, isVisibleTo, expectedFrom: null,
            notifyReason: to == OrderStatus.RejectedByStore ? reason : null, cancellationToken);

    /// <summary>Le magasin accepte : la commande part en recherche de livreur, proposée aux livreurs de la ville.</summary>
    public async Task<OrderGroup> AcceptByStoreAsync(string reference, Guid storeId, CancellationToken cancellationToken)
    {
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.AcceptedByStore, null,
            o => o.Rows[0].Product.StoreId == storeId, expectedFrom: null, notifyReason: null, cancellationToken);
        logger.OrderAccepted(reference, storeId);
        return order;
    }

    /// <summary>Le magasin refuse (rupture, fermé, autre) : le stock revient, le client est prévenu.</summary>
    public async Task<OrderGroup> RejectByStoreAsync(
        string reference, Guid storeId, OrderRejectionReason reason, string? details, CancellationToken cancellationToken)
    {
        var text = RejectionText(reason, details);
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.RejectedByStore, text,
            o => o.Rows[0].Product.StoreId == storeId, expectedFrom: null, notifyReason: text, cancellationToken);
        logger.OrderRefused(reference, storeId, text);
        return order;
    }

    public static string RejectionText(OrderRejectionReason reason, string? details)
    {
        details = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        var label = reason switch
        {
            OrderRejectionReason.OutOfStock => "Un produit est en rupture de stock",
            OrderRejectionReason.StoreClosed => "Le magasin est fermé",
            _ => "Refusée par le magasin",
        };
        var text = details is null ? $"{label}." : $"{label} : {details}";
        return text.Length > Order.ReasonMaxLength ? text[..Order.ReasonMaxLength] : text;
    }

    /// <summary>
    /// Un livreur de la ville du magasin accepte la mission : Mobile Money → en attente de paiement (« Payer maintenant ») ;
    /// paiement à la livraison → en préparation directement. Commande d'une autre ville : 404.
    /// </summary>
    public async Task<OrderGroup> AcceptByDriverAsync(string reference, Guid driverCityId, CancellationToken cancellationToken)
    {
        var order = await TransitionCoreAsync(reference,
            o => OrderStateMachine.IsMobileMoney(o.PaymentMethod) ? OrderStatus.AwaitingPayment : OrderStatus.Preparing,
            null, o => o.Rows[0].Product.Store.CityId == driverCityId, expectedFrom: OrderStatus.AcceptedByStore,
            notifyReason: null, cancellationToken);
        logger.OrderAcceptedByDriver(reference, order.Status.ToString());
        return order;
    }

    /// <summary>
    /// Mobile Money ↔ paiement à la livraison tant que la commande n'est pas payée (sinon 409 « payment_method_locked »).
    /// En attente de paiement, passer à la livraison envoie la commande en préparation (le livreur a déjà accepté).
    /// </summary>
    public async Task<OrderGroup> ChangePaymentMethodAsync(
        string reference, Guid clientId, PaymentMethod method, CancellationToken cancellationToken)
    {
        var platform = await settings.GetAsync(cancellationToken);
        var strategy = db.Database.CreateExecutionStrategy();
        var (order, previous, previousMethod) = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var rows = await LoadRowsAsync(reference, cancellationToken);
            if (rows.Count == 0 || rows[0].ClientId != clientId)
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = rows[0].Status;
            var fromMethod = rows[0].PaymentMethod;
            if (fromMethod == method)
            {
                return (new OrderGroup(rows), from, fromMethod);
            }

            if (!OrderStateMachine.CanChangePaymentMethod(from))
            {
                throw ApiException.Conflict(
                    "La commande est déjà payée ou en préparation : le moyen de paiement ne peut plus changer.",
                    "payment_method_locked");
            }

            if (!platform.IsEnabled(method))
            {
                throw ApiException.BadRequest("Ce moyen de paiement n'est pas disponible pour le moment. Choisissez-en un autre.", "payment_method_disabled");
            }

            var to = from == OrderStatus.AwaitingPayment && !OrderStateMachine.IsMobileMoney(method) ? OrderStatus.Preparing : from;
            foreach (var row in rows)
            {
                row.PaymentMethod = method;
                row.Status = to;
            }

            await db.SaveChangesAsync(cancellationToken); // Version : 409 si la commande a changé entre-temps
            await transaction.CommitAsync(cancellationToken);
            return (new OrderGroup(rows), from, fromMethod);
        });

        if (previousMethod != method)
        {
            logger.OrderPaymentMethodChanged(reference, previousMethod.ToString(), method.ToString());
            await NotifyAsync(order, previous, null, cancellationToken);
        }

        return order;
    }

    /// <summary>
    /// Expirations (toutes les minutes, <see cref="OrderExpirationWorker"/>), délais lus dans les paramètres :
    /// magasin sans réponse → expirée ; aucun livreur → expirée ; paiement non fait 15 min après l'accord du
    /// livreur → annulée. Le stock revient et le client est prévenu (« Commander ailleurs »).
    /// Une commande qui change entre-temps (le magasin accepte au même moment) est laissée telle quelle.
    /// </summary>
    /// <returns>Nombre de commandes expirées ou annulées.</returns>
    public async Task<int> ExpireDueAsync(CancellationToken cancellationToken)
    {
        var platform = await settings.GetAsync(cancellationToken);
        var now = time.GetUtcNow().UtcDateTime;
        var storeLimit = now.AddMinutes(-platform.StoreAcceptanceTimeoutMinutes);
        var driverLimit = now.AddMinutes(-platform.DriverSearchTimeoutMinutes);
        var paymentLimit = now - PaymentTimeout;

        var due = await db.Orders.AsNoTracking()
            .Where(o => (o.Status == OrderStatus.Placed && o.CreatedAt <= storeLimit)
                || (o.Status == OrderStatus.AcceptedByStore && o.StoreAcceptedAt <= driverLimit)
                || (o.Status == OrderStatus.AwaitingPayment && o.DriverAcceptedAt <= paymentLimit))
            .Select(o => new { o.Reference, o.Status })
            .Distinct()
            .ToListAsync(cancellationToken);

        var count = 0;
        foreach (var order in due)
        {
            var (to, reason) = order.Status switch
            {
                OrderStatus.Placed => (OrderStatus.Expired, StoreTimeoutReason),
                OrderStatus.AcceptedByStore => (OrderStatus.Expired, DriverTimeoutReason),
                _ => (OrderStatus.Cancelled, PaymentTimeoutReason),
            };

            try
            {
                await TransitionCoreAsync(order.Reference, _ => to, null, _ => true, expectedFrom: order.Status,
                    notifyReason: reason, cancellationToken);
                logger.OrderExpired(order.Reference, OrderStateMachine.Label(to), reason);
                count++;
            }
            catch (Exception ex) when (ex is ApiException or DbUpdateConcurrencyException)
            {
                // Changée entre-temps (acceptée, annulée, payée) : rien à faire.
            }
        }

        return count;
    }

    private async Task<OrderGroup> TransitionCoreAsync(
        string reference,
        Func<OrderGroup, OrderStatus> target,
        string? reason,
        Func<OrderGroup, bool> isVisibleTo,
        OrderStatus? expectedFrom,
        string? notifyReason,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var (order, from) = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var rows = await LoadRowsAsync(reference, cancellationToken);
            if (rows.Count == 0 || !isVisibleTo(new OrderGroup(rows)))
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = rows[0].Status;
            if (expectedFrom is { } expected && from != expected)
            {
                throw ApiException.Conflict(
                    $"Action impossible : la commande est « {OrderStateMachine.Label(from)} ».", "invalid_transition");
            }

            var to = target(new OrderGroup(rows));
            OrderStateMachine.EnsureCanTransition(from, to, rows[0].PaymentMethod);

            var now = time.GetUtcNow().UtcDateTime;
            reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            foreach (var row in rows)
            {
                row.Status = to;
                switch (to)
                {
                    case OrderStatus.AcceptedByStore:
                        row.StoreAcceptedAt = now;
                        break;
                    case OrderStatus.AwaitingPayment:
                    case OrderStatus.Preparing when from == OrderStatus.AcceptedByStore: // livreur trouvé (paiement à la livraison)
                        row.DriverAcceptedAt = now;
                        break;
                    case OrderStatus.Paid:
                        row.PaidAt = now;
                        break;
                    case OrderStatus.Delivered:
                        row.DeliveredAt = now;
                        row.PaidAt ??= now; // paiement à la livraison : encaissé à la remise
                        break;
                    case OrderStatus.RejectedByStore:
                        row.RejectionReason = reason;
                        break;
                }

                if (OrderStateMachine.ReleasesStock(to))
                {
                    await db.Products.Where(p => p.Id == row.ProductId).ExecuteUpdateAsync(s => s
                        .SetProperty(p => p.Stock, p => p.Stock + row.Quantity)
                        .SetProperty(p => p.UpdatedAt, now), cancellationToken);
                }
            }

            await db.SaveChangesAsync(cancellationToken); // Version : échoue si une ligne a changé entre-temps
            await transaction.CommitAsync(cancellationToken);
            return (new OrderGroup(rows), from);
        });

        await NotifyAsync(order, from, notifyReason, cancellationToken);
        return order;
    }

    /// <summary>Lignes de la commande avec produit et magasin (appartenance, ville, diffusion).</summary>
    private Task<List<Order>> LoadRowsAsync(string reference, CancellationToken cancellationToken) =>
        db.Orders
            .Include(o => o.Product).ThenInclude(p => p.Store)
            .Where(o => o.Reference == reference)
            .ToListAsync(cancellationToken);

    private Task NotifyAsync(OrderGroup order, OrderStatus? previous, string? reason, CancellationToken cancellationToken)
    {
        var store = order.Rows[0].Product.Store;
        return notifier.NotifyAsync(
            new OrderChange(order, previous, reason, store.Id, store.Name, store.Address, store.CityId, time.GetUtcNow().UtcDateTime),
            cancellationToken);
    }

    /// <summary>
    /// « Me localiser » après la commande (écran 11b) : remplace la position et le repère de toutes les lignes tant que
    /// le livreur n'est pas parti avec la commande. Position hors de la zone de la ville du magasin : 400.
    /// </summary>
    public async Task<OrderGroup> UpdateDeliveryLocationAsync(
        string reference, Guid clientId, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        var rows = await db.Orders
            .Include(o => o.Product).ThenInclude(p => p.Store).ThenInclude(s => s.City)
            .Where(o => o.Reference == reference && o.ClientId == clientId)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            throw ApiException.NotFound("Commande introuvable.", "order_not_found");
        }

        if (!OrderStateMachine.CanChangeDeliveryLocation(rows[0].Status))
        {
            throw ApiException.Conflict("Le livreur est déjà en route : l'adresse ne peut plus changer. Appelez-le si besoin.", "location_locked");
        }

        // Ville de livraison = ville du magasin (commande → produit → magasin → ville).
        EnsureInZone(rows[0].Product.Store.City, request.Latitude, request.Longitude);

        var landmark = string.IsNullOrWhiteSpace(request.Landmark) ? null : request.Landmark.Trim();
        foreach (var row in rows)
        {
            row.DeliveryLatitude = request.Latitude;
            row.DeliveryLongitude = request.Longitude;
            row.DeliveryLandmark = landmark;
        }

        await db.SaveChangesAsync(cancellationToken); // Version : 409 si la commande a changé entre-temps
        return new OrderGroup(rows);
    }

    /// <summary>Commission sur le montant des produits (pas sur les frais de livraison), arrondie au franc.</summary>
    public static decimal CommissionOf(decimal amount, decimal percent) =>
        Math.Round(amount * percent / 100m, 0, MidpointRounding.AwayFromZero);



    private async Task<Store> LoadOrderableStoreAsync(
        Guid storeId, DeliveryAddressRequest delivery, CancellationToken cancellationToken)
    {
        var store = await db.Stores.AsNoTracking()
            .Include(s => s.City)
            .Include(s => s.OpeningHours)
            .AsSplitQuery()
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null || store.Status != StoreStatus.Active || store.City.Status != CityStatus.Active)
        {
            throw ApiException.BadRequest("Ce magasin n'accepte pas de commandes.", "store_unavailable");
        }

        // Le client peut commander dans une autre ville que sa ville par défaut (qui ne change pas) :
        // la livraison se fait dans la ville du magasin, à l'adresse qu'il indique.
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
}
