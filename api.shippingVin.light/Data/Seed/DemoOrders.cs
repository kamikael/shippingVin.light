using api.shippingVin.light.Cities;
using api.shippingVin.light.Orders;
using api.shippingVin.light.Products;
using api.shippingVin.light.Stores;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Data.Seed;

/// <summary>
/// Commandes de démo (mode test), complétées à chaque démarrage de l'API : pour chaque magasin de démo actif,
/// <see cref="PerStatus"/> commandes « à valider » (le magasin accepte ou refuse) et autant de missions disponibles
/// (acceptées par le magasin, en attente d'un livreur de la ville). Elles expirent comme les vraies (délais de la page
/// « Villes et paramètres ») ; un redémarrage de l'API en recrée. Stock réservé, montants et commission comme l'API.
/// </summary>
internal static class DemoOrders
{
    public const int PerStatus = 2;

    /// <summary>Adresses écrites des clients et décalage par rapport au magasin (position « Me localiser »).</summary>
    private static readonly Dictionary<Guid, (string Landmark, double Lat, double Lng)[]> Addresses = new()
    {
        [CityConfiguration.DoualaId] =
        [
            ("Akwa, rue Joss, immeuble bleu, 2e étage", 0.006, 0.004),
            ("Bonapriso, rue Njo-Njo, portail vert", -0.012, -0.006),
            ("Bonamoussadi, carrefour Kotto, près de la pharmacie", 0.031, 0.018),
            ("Deïdo, face à l'école publique", 0.015, -0.002),
        ],
        [CityConfiguration.YaoundeId] =
        [
            ("Bastos, rue Ernest Atangana, villa 12", 0.004, 0.003),
            ("Mvog-Mbi, derrière la station Total", -0.025, 0.010),
            ("Omnisport, près du stade", 0.012, 0.021),
        ],
    };

    /// <returns>Nombre de commandes créées.</returns>
    public static async Task<int> TopUpAsync(AppDbContext db, IReadOnlyCollection<string> clientEmails)
    {
        var suffix = "@" + DemoDataSeeder.EmailDomain;
        var created = 0;
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            created = 0;
            await using var transaction = await db.Database.BeginTransactionAsync();
            var settings = await db.PlatformSettings.AsNoTracking().SingleAsync();
            var clients = await db.Users.AsNoTracking().Where(u => u.Email != null && clientEmails.Contains(u.Email)).OrderBy(u => u.Email).ToListAsync();
            var stores = await db.Stores.AsNoTracking().Include(s => s.City)
                .Where(s => s.Status == StoreStatus.Active && s.Owner.Email != null && s.Owner.Email.EndsWith(suffix))
                .OrderBy(s => s.Name).ToListAsync();

            foreach (var store in stores)
            {
                var cityClients = clients.Where(c => c.CityId == store.CityId).ToList();
                var products = await db.Products.Where(p => p.StoreId == store.Id && p.IsActive && p.Stock >= 3).OrderBy(p => p.Name).ToListAsync();
                if (cityClients.Count == 0 || products.Count == 0)
                {
                    continue;
                }

                var counter = await db.Orders.CountAsync(o => o.StoreId == store.Id); // varie produits, clients et adresses
                foreach (var status in new[] { OrderStatus.Placed, OrderStatus.AcceptedByStore })
                {
                    var pending = await db.Orders.CountAsync(o => o.StoreId == store.Id && o.Status == status);
                    for (var i = pending; i < PerStatus; i++, counter++)
                    {
                        await AddOrderAsync(db, store, status, products, cityClients[counter % cityClients.Count], settings, counter,
                            withPosition: !(status == OrderStatus.AcceptedByStore && i == 1)); // une mission sans position GPS
                        created++;
                    }
                }
            }

            await transaction.CommitAsync();
        });

        return created;
    }

    private static async Task AddOrderAsync(
        AppDbContext db, Store store, OrderStatus status, List<Product> products, Data.Identity.AppUser client,
        Settings.PlatformSettings settings, int counter, bool withPosition)
    {
        var method = counter % 2 == 0 && settings.MtnMobileMoneyEnabled || !settings.CashOnDeliveryEnabled
            ? PaymentMethod.MtnMobileMoney
            : PaymentMethod.CashOnDelivery;
        var addresses = Addresses.GetValueOrDefault(store.CityId) ?? [("Près du marché central", 0.005, 0.005)];
        var (landmark, dLat, dLng) = addresses[counter % addresses.Length];
        var now = DateTime.UtcNow;

        var order = new Order
        {
            Reference = await OrderReferences.NextAsync(db, default),
            ClientId = client.Id,
            StoreId = store.Id,
            Status = status,
            PaymentMethod = method,
            DeliveryFee = store.City.DeliveryFee,
            CommissionPercent = settings.CommissionPercent,
            DeliveryLatitude = withPosition ? store.Latitude + dLat : null,
            DeliveryLongitude = withPosition ? store.Longitude + dLng : null,
            DeliveryLandmark = landmark,
            DeliveryPhone = client.PhoneNumber ?? "+237670000010",
            StoreAcceptedAt = status == OrderStatus.AcceptedByStore ? now : null,
        };

        // 1 à 3 bouteilles : une ligne, parfois deux.
        var picks = counter % 3 == 0 ? new[] { (products[counter % products.Count], 2) } : [(products[counter % products.Count], 1)];
        if (counter % 2 == 1 && products.Count > 1)
        {
            picks = [.. picks, (products[(counter + 1) % products.Count], 1)];
        }

        foreach (var (product, quantity) in picks.DistinctBy(p => p.Item1.Id))
        {
            product.Stock -= quantity; // stock réservé, comme une vraie commande
            var unitPrice = product.PromoPrice ?? product.Price;
            order.Lines.Add(new OrderLine
            {
                ProductId = product.Id,
                ProductName = product.Name,
                UnitPrice = unitPrice,
                Quantity = quantity,
                LineTotal = unitPrice * quantity,
            });
        }

        order.Subtotal = order.Lines.Sum(l => l.LineTotal);
        order.Total = order.Subtotal + order.DeliveryFee;
        order.CommissionAmount = OrderService.CommissionOf(order.Subtotal, settings.CommissionPercent);
        db.Orders.Add(order);
        await db.SaveChangesAsync(); // référence suivante calculée sur les commandes enregistrées
    }
}
