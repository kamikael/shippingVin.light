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
    ILogger<OrderService> logger)
{
    public const int MaxLines = 50;
    public const int MaxQuantityPerLine = 99;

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

            var deliveryCity = await LoadDeliveryCityAsync(request.CityId, cancellationToken);
            var store = await LoadOrderableStoreAsync(request.StoreId, deliveryCity, request.Delivery, cancellationToken);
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
                    DeliveryFee = deliveryCity.DeliveryFee,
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
            return new OrderGroup(rows);
        });

        logger.OrderCreated(group.Reference, clientId, request.StoreId, group.Total);
        return group;
    }

    /// <summary>
    /// Fait passer toutes les lignes de la commande <paramref name="reference"/> à <paramref name="to"/> si la machine à
    /// états l'autorise (sinon 409). <paramref name="isVisibleTo"/> : la commande appartient-elle à l'appelant ?
    /// Sinon 404 (on ne révèle pas son existence).
    /// </summary>
    public async Task<OrderGroup> TransitionAsync(
        string reference,
        OrderStatus to,
        string? reason,
        Func<OrderGroup, bool> isVisibleTo,
        CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var rows = await db.Orders.Where(o => o.Reference == reference).ToListAsync(cancellationToken);
            if (rows.Count == 0 || !isVisibleTo(new OrderGroup(rows)))
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = rows[0].Status;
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
            return new OrderGroup(rows);
        });
    }

    /// <summary>
    /// « Me localiser » après la commande (écran 11b) : remplace la position et le repère de toutes les lignes tant que
    /// le livreur n'est pas parti avec la commande. Position hors de la zone de toutes les villes du magasin : 400.
    /// </summary>
    public async Task<OrderGroup> UpdateDeliveryLocationAsync(
        string reference, Guid clientId, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        var rows = await db.Orders
            .Include(o => o.Product).ThenInclude(p => p.Store).ThenInclude(s => s.Cities).ThenInclude(c => c.City)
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

        // La ville de livraison n'est pas enregistrée : la position doit être dans la zone d'une des villes du magasin.
        var storeCities = rows[0].Product.Store.Cities.Select(c => c.City).ToList();
        if (request.Latitude is { } lat && request.Longitude is { } lng && !storeCities.Any(c => c.ContainsPosition(lat, lng)))
        {
            throw ApiException.BadRequest(
                "Cette position est hors des zones de livraison du magasin. Vérifiez votre position ou indiquez seulement des précisions.",
                "address_out_of_zone");
        }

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

    /// <summary>Ville de livraison choisie dans l'app : elle doit être desservie (active).</summary>
    private async Task<Cities.City> LoadDeliveryCityAsync(Guid cityId, CancellationToken cancellationToken) =>
        await db.Cities.AsNoTracking().SingleOrDefaultAsync(c => c.Id == cityId && c.Status == CityStatus.Active, cancellationToken)
        ?? throw ApiException.BadRequest("Cette ville n'est pas desservie pour le moment.", "city_unavailable");

    private async Task<Store> LoadOrderableStoreAsync(
        Guid storeId, Cities.City deliveryCity, DeliveryAddressRequest delivery, CancellationToken cancellationToken)
    {
        var store = await db.Stores.AsNoTracking()
            .Include(s => s.Cities).ThenInclude(c => c.City)
            .Include(s => s.OpeningHours)
            .AsSplitQuery()
            .SingleOrDefaultAsync(s => s.Id == storeId, cancellationToken);

        if (store is null || store.Status != StoreStatus.Active)
        {
            throw ApiException.BadRequest("Ce magasin n'accepte pas de commandes.", "store_unavailable");
        }

        if (store.Cities.All(c => c.CityId != deliveryCity.Id))
        {
            throw ApiException.BadRequest($"Ce magasin ne livre pas à {deliveryCity.Name}.", "store_other_city");
        }

        EnsureInZone(deliveryCity, delivery.Latitude, delivery.Longitude);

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
