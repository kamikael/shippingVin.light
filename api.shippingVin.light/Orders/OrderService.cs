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
using shared.shippingVin.light.Contracts.Drivers;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Validation;

namespace api.shippingVin.light.Orders;

/// <summary>
/// Création et changements d'état des commandes (<see cref="Order"/> et ses <see cref="OrderLine"/>), dans une transaction :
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
        var created = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear(); // nouvel essai après une erreur réseau : on repart de zéro
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var store = await LoadOrderableStoreAsync(request.StoreId, request.Delivery, cancellationToken);
            var products = await LoadProductsAsync(store.Id, quantities, cancellationToken);
            var reference = await NextReferenceAsync(cancellationToken);
            var landmark = string.IsNullOrWhiteSpace(request.Delivery.Landmark) ? null : request.Delivery.Landmark.Trim();

            var order = new Order
            {
                Reference = reference,
                ClientId = clientId,
                StoreId = store.Id,
                Status = OrderStatus.Placed,
                PaymentMethod = request.PaymentMethod,
                DeliveryFee = store.City.DeliveryFee, // livraison dans la ville du magasin
                CommissionPercent = platform.CommissionPercent,
                DeliveryLatitude = request.Delivery.Latitude,
                DeliveryLongitude = request.Delivery.Longitude,
                DeliveryLandmark = landmark,
                DeliveryPhone = phone,
            };

            foreach (var product in products)
            {
                var quantity = quantities[product.Id];
                await ReserveStockAsync(product, quantity, cancellationToken);

                var unitPrice = product.PromoPrice ?? product.Price; // prix en base, jamais celui du client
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
            order.CommissionAmount = CommissionOf(order.Subtotal, platform.CommissionPercent);

            db.Orders.Add(order);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return (Order: order, Store: store);
        });

        logger.OrderCreated(created.Order.Reference, clientId, request.StoreId, created.Order.Total);
        await NotifyAsync(created.Order, created.Store, null, null, cancellationToken);
        return created.Order;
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
    public Task<Order> TransitionAsync(
        string reference,
        OrderStatus to,
        string? reason,
        Func<Order, bool> isVisibleTo,
        CancellationToken cancellationToken) =>
        TransitionCoreAsync(reference, _ => to, reason, isVisibleTo, expectedFrom: null,
            notifyReason: to == OrderStatus.RejectedByStore ? reason : null, cancellationToken);

    /// <summary>
    /// Annulation par le client : seulement avant paiement (en attente du magasin, de livreur ou de paiement).
    /// Une commande bloquée pour vérification du paiement ne s'annule pas ici (administrateur).
    /// </summary>
    public Task<Order> CancelByClientAsync(string reference, Guid clientId, string? reason, CancellationToken cancellationToken) =>
        TransitionCoreAsync(reference, o => OrderStateMachine.CanCancelByClient(o.Status)
                ? OrderStatus.Cancelled
                : throw ApiException.Conflict(
                    $"Action impossible : la commande est « {OrderStateMachine.Label(o.Status)} » et ne peut plus être annulée.",
                    "invalid_transition"),
            reason, o => o.ClientId == clientId, expectedFrom: null, notifyReason: null, cancellationToken);

    /// <summary>Le magasin accepte : la commande part en recherche de livreur, proposée aux livreurs de la ville.</summary>
    public async Task<Order> AcceptByStoreAsync(string reference, Guid storeId, CancellationToken cancellationToken)
    {
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.AcceptedByStore, null,
            o => o.StoreId == storeId, expectedFrom: null, notifyReason: null, cancellationToken);
        logger.OrderAccepted(reference, storeId);
        return order;
    }

    /// <summary>Le magasin refuse (rupture, fermé, autre) : le stock revient, le client est prévenu.</summary>
    public async Task<Order> RejectByStoreAsync(
        string reference, Guid storeId, OrderRejectionReason reason, string? details, CancellationToken cancellationToken)
    {
        var text = RejectionText(reason, details);
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.RejectedByStore, text,
            o => o.StoreId == storeId, expectedFrom: null, notifyReason: text, cancellationToken);
        logger.OrderRefused(reference, storeId, text);
        return order;
    }

    public static string RejectionText(OrderRejectionReason reason, string? details)
    {
        details = string.IsNullOrWhiteSpace(details) ? null : details.Trim();
        var label = reason switch
        {
            OrderRejectionReason.OutOfStock => "Un produit est en rupture de stock",
            OrderRejectionReason.QuantityUnavailable => "La quantité demandée n'est pas disponible",
            OrderRejectionReason.StoreClosed => "Le magasin est sur le point de fermer",
            _ => "Refusée par le magasin",
        };
        var text = details is null ? $"{label}." : $"{label} : {details}";
        return text.Length > Order.ReasonMaxLength ? text[..Order.ReasonMaxLength] : text;
    }

    /// <summary>
    /// « Confirmer la remise » par le livreur de la commande (Driver.Id) : aucune bouteille sans contrôle d'âge (400 sinon).
    /// Livrée, livraison livrée, compteur du livreur +1. Paiement à la livraison : espèces encaissées, montant reçu = montant
    /// à encaisser ; le paiement en espèces est enregistré et s'ajoute à ses espèces à reverser. Autre livreur : 404.
    /// </summary>
    public async Task<Order> ConfirmDeliveryAsync(string reference, Guid driverId, DeliverMissionRequest request, CancellationToken cancellationToken)
    {
        if (!request.IdVerified || request.IdDocument is not { } document)
        {
            throw ApiException.BadRequest("Vérifiez la pièce d'identité : aucune commande n'est remise sans contrôle d'âge.", "age_not_verified");
        }

        DateTime deliveredAt = default;
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.Delivered, null,
            o => o.CurrentDelivery is { IsInProgress: true } d && d.DriverId == driverId,
            expectedFrom: OrderStatus.InDelivery, notifyReason: null, cancellationToken,
            apply: (o, delivery, now) =>
            {
                if (OrderStateMachine.CashToCollect(o) is > 0 and var cash)
                {
                    if (!request.CashCollected)
                    {
                        throw ApiException.BadRequest("Encaissez les espèces avant de confirmer la remise.", "cash_not_collected");
                    }

                    if (request.AmountReceived != cash)
                    {
                        throw ApiException.BadRequest($"Montant reçu différent du montant à encaisser ({cash:0} FCFA).", "cash_amount_mismatch");
                    }
                }

                delivery!.AgeVerified = true;
                delivery.IdDocument = document;
                deliveredAt = now;
            });
        logger.DeliveryConfirmed(reference, driverId, DeliveryOutcomeLabels.Of(document), deliveredAt);
        return order;
    }

    /// <summary>
    /// « Signaler un échec de livraison » (livreur de la mission) : commande échouée, livraison échouée, colis rapporté au
    /// magasin (stock rendu), livreur libéré. Âge non prouvé ou client mineur : signalement sur le client et, si Mobile Money
    /// déjà encaissé, paiement « à rembourser ». Autre livreur : 404 ; pas en cours de livraison : 409.
    /// </summary>
    public async Task<Order> FailDeliveryAsync(string reference, Guid driverId, DeliveryFailureReason reason, CancellationToken cancellationToken)
    {
        var label = DeliveryOutcomeLabels.Of(reason);
        var ageRelated = DeliveryOutcomeLabels.IsAgeRelated(reason);
        var refund = false;
        DateTime failedAt = default;
        var order = await TransitionCoreAsync(reference, _ => OrderStatus.DeliveryFailed, null,
            o => o.CurrentDelivery is { IsInProgress: true } d && d.DriverId == driverId,
            expectedFrom: OrderStatus.InDelivery, notifyReason: $"Livraison impossible : {label}.", cancellationToken,
            apply: (o, delivery, now) =>
            {
                delivery!.FailureReason = reason;
                failedAt = now;
                if (!ageRelated)
                {
                    return;
                }

                db.CustomerReports.Add(new Customers.CustomerReport
                {
                    ClientId = o.ClientId,
                    OrderId = o.Id,
                    Type = CustomerReportType.AgeRefusedAtDelivery,
                    Comment = $"{label} à la livraison de la commande {o.Reference}.",
                });

                foreach (var paid in o.Payments.Where(p => p.Status == PaymentStatus.Paid && OrderStateMachine.IsMobileMoney(p.Method)))
                {
                    paid.Status = PaymentStatus.RefundPending; // « À rembourser » côté admin (A4)
                    refund = true;
                }
            });
        logger.DeliveryFailed(reference, driverId, failedAt, label, ageRelated, refund);
        return order;
    }

    /// <summary>
    /// « J'ai récupéré la commande » (livreur de la mission) : en cours de livraison ; client et magasin prévenus.
    /// Mobile Money pas encore payé : 409 (la commande n'est pas « à préparer »).
    /// </summary>
    public async Task<Order> PickUpAsync(string reference, Guid driverId, CancellationToken cancellationToken)
    {
        try
        {
            return await TransitionCoreAsync(reference, _ => OrderStatus.InDelivery, null,
                o => o.CurrentDelivery is { IsInProgress: true } d && d.DriverId == driverId,
                expectedFrom: null, notifyReason: null, cancellationToken);
        }
        catch (ApiException ex) when (ex.Code == "invalid_transition")
        {
            throw ApiException.Conflict("La commande n'est pas encore prête à partir : attendez le paiement ou la préparation.", "not_ready_for_pickup");
        }
    }

    /// <summary>
    /// « Marquer comme prête » : seulement « À préparer » (Mobile Money : donc après le paiement). Le livreur est prévenu.
    /// </summary>
    public Task<Order> MarkReadyAsync(string reference, Guid storeId, CancellationToken cancellationToken) =>
        TransitionCoreAsync(reference, _ => OrderStatus.ReadyForPickup, null, o => o.StoreId == storeId,
            expectedFrom: OrderStatus.Preparing, notifyReason: null, cancellationToken);

    /// <summary>
    /// Un livreur accepte la mission : seulement validé, disponible et de la ville du magasin (sinon 409, ou 404 pour une
    /// autre ville). Mobile Money → en attente de paiement (« Payer maintenant ») ; paiement à la livraison → en préparation.
    /// </summary>
    public async Task<Order> AcceptByDriverAsync(string reference, Guid driverId, CancellationToken cancellationToken)
    {
        var driver = await db.Drivers.AsNoTracking().SingleOrDefaultAsync(d => d.Id == driverId, cancellationToken)
            ?? throw ApiException.NotFound("Livreur introuvable.", "driver_not_found");
        if (driver.Status != DriverStatus.Active)
        {
            throw ApiException.Conflict("Votre compte livreur n'est pas encore validé : vous ne pouvez pas prendre de mission.", "driver_not_active");
        }

        if (!driver.IsAvailable)
        {
            throw ApiException.Conflict("Passez « disponible » pour prendre une mission.", "driver_unavailable");
        }

        var current = await db.Orders.AsNoTracking().Where(o => o.Reference == reference).Select(o => (OrderStatus?)o.Status)
            .SingleOrDefaultAsync(cancellationToken);
        if (current is { } status && status != OrderStatus.AcceptedByStore && OrderStateMachine.Offerable.Contains(status))
        {
            return await TakeOverAsync(reference, driver, cancellationToken); // reproposée après un abandon
        }

        Order order;
        try
        {
            order = await TransitionCoreAsync(reference,
                o => OrderStateMachine.IsMobileMoney(o.PaymentMethod) ? OrderStatus.AwaitingPayment : OrderStatus.Preparing,
                null, o => o.Store.CityId == driver.CityId, expectedFrom: OrderStatus.AcceptedByStore,
                notifyReason: null, cancellationToken, driverId);
        }
        catch (Exception ex) when (ex is DbUpdateException || ex is ApiException { Code: "invalid_transition" })
        {
            // Premier arrivé gagne : si un autre livreur a la livraison en cours, la mission est prise.
            db.ChangeTracker.Clear();
            var taken = await db.Deliveries.AnyAsync(d => d.Order.Reference == reference && d.DriverId != driverId
                && Delivery.InProgress.Contains(d.Status), cancellationToken);
            if (taken)
            {
                throw ApiException.Conflict("Un autre livreur a déjà pris cette mission.", "mission_taken");
            }

            throw;
        }

        logger.OrderAcceptedByDriver(reference, order.Status.ToString());
        return order;
    }

    /// <summary>
    /// « Je ne peux plus faire cette mission » (livreur de la mission, avant « J'ai récupéré la commande ») : livraison
    /// abandonnée, livreur libéré, mission reproposée aux autres livreurs de la ville. La commande garde son état (paiement
    /// attendu, payée, en préparation, prête) ; le client est prévenu. Autre livreur : 404 ; déjà récupérée : 409.
    /// </summary>
    public async Task<Order> AbandonMissionAsync(string reference, Guid driverId, MissionAbandonReason reason, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var order = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var order = await LoadAsync(reference, cancellationToken);
            if (order?.CurrentDelivery is not { IsInProgress: true } delivery || delivery.DriverId != driverId)
            {
                throw ApiException.NotFound("Mission introuvable.", "mission_not_found");
            }

            if (delivery.Status is not (DeliveryStatus.Accepted or DeliveryStatus.AtStore) || !OrderStateMachine.Offerable.Contains(order.Status))
            {
                throw ApiException.Conflict("Vous avez déjà récupéré la commande : livrez-la ou signalez un échec de livraison.", "already_picked_up");
            }

            delivery.Status = DeliveryStatus.Abandoned;
            delivery.Driver.IsOnMission = false;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return order;
        });

        logger.MissionAbandoned(reference, driverId, DeliveryOutcomeLabels.Of(reason));
        await NotifyDriverChangeAsync(order, OrderChangeKind.DriverAbandoned, driverId, cancellationToken);
        return order;
    }

    /// <summary>
    /// Reprise d'une mission reproposée (après un abandon) : nouvelle livraison, la commande garde son état. Premier arrivé
    /// gagne (409 « mission_taken ») ; le livreur qui l'a abandonnée ne peut pas la reprendre (409 « mission_abandoned »).
    /// </summary>
    private async Task<Order> TakeOverAsync(string reference, Drivers.Driver driver, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        Order order;
        try
        {
            order = await strategy.ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

                var order = await LoadAsync(reference, cancellationToken);
                if (order is null || order.Store.CityId != driver.CityId)
                {
                    throw ApiException.NotFound("Commande introuvable.", "order_not_found");
                }

                if (order.Deliveries.Any(d => d.IsInProgress))
                {
                    throw ApiException.Conflict("Un autre livreur a déjà pris cette mission.", "mission_taken");
                }

                if (!OrderStateMachine.Offerable.Contains(order.Status))
                {
                    throw ApiException.Conflict(
                        $"Action impossible : la commande est « {OrderStateMachine.Label(order.Status)} ».", "invalid_transition");
                }

                if (order.Deliveries.Any(d => d.DriverId == driver.Id))
                {
                    throw ApiException.Conflict("Vous avez abandonné cette mission : elle est proposée aux autres livreurs.", "mission_abandoned");
                }

                await StartDeliveryAsync(order, driver.Id, time.GetUtcNow().UtcDateTime, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                foreach (var started in order.Deliveries.Where(d => d.Driver is null))
                {
                    await db.Entry(started).Reference(d => d.Driver).Query().Include(d => d.User).LoadAsync(cancellationToken);
                }

                return order;
            });
        }
        catch (DbUpdateException)
        {
            // Deux livreurs en même temps : une seule livraison en cours par commande (index unique).
            throw ApiException.Conflict("Un autre livreur a déjà pris cette mission.", "mission_taken");
        }

        logger.MissionTakenOver(reference, driver.Id, order.Status.ToString());
        await NotifyDriverChangeAsync(order, OrderChangeKind.DriverReplaced, driver.Id, cancellationToken);
        return order;
    }

    /// <summary>La livraison (classe d'association commande – livreur) commence : gain, espèces à encaisser, livreur occupé.</summary>
    private async Task StartDeliveryAsync(Order order, Guid driverId, DateTime now, CancellationToken cancellationToken)
    {
        order.Deliveries.Add(new Delivery
        {
            OrderId = order.Id,
            DriverId = driverId,
            Status = DeliveryStatus.Accepted,
            DriverEarning = order.DeliveryFee, // gain du livreur : les frais de livraison
            CashToCollect = OrderStateMachine.CashToCollect(order) is > 0 and var toCollect ? toCollect : null,
            AcceptedAt = now,
        });
        await db.Drivers.Where(d => d.Id == driverId).ExecuteUpdateAsync(u => u
            .SetProperty(d => d.IsOnMission, true).SetProperty(d => d.UpdatedAt, now), cancellationToken);
    }

    /// <summary>
    /// Livreur parti ou remplacé (l'état de la commande ne change pas) : client, magasin et admins mis à jour ; mission
    /// proposée (ou retirée) aux livreurs validés et disponibles de la ville, sauf ceux qui l'ont déjà eue.
    /// </summary>
    private async Task NotifyDriverChangeAsync(Order order, OrderChangeKind kind, Guid actingDriverId, CancellationToken cancellationToken)
    {
        var alreadyHad = order.Deliveries.Select(d => d.DriverId).Append(actingDriverId).ToList();
        var drivers = await db.Drivers.AsNoTracking()
            .Where(d => d.CityId == order.Store.CityId && d.Status == DriverStatus.Active && d.IsAvailable && !alreadyHad.Contains(d.Id))
            .Select(d => d.UserId)
            .ToListAsync(cancellationToken);
        await notifier.NotifyAsync(new OrderChange(order, order.Status, null, order.Store.Id, order.Store.Name, order.Store.Address,
            order.Store.CityId, time.GetUtcNow().UtcDateTime, drivers, kind), cancellationToken);
    }

    /// <summary>
    /// Mobile Money ↔ paiement à la livraison tant que la commande n'est pas payée (sinon 409 « payment_method_locked »).
    /// En attente de paiement, passer à la livraison envoie la commande en préparation (le livreur a déjà accepté).
    /// </summary>
    public async Task<Order> ChangePaymentMethodAsync(
        string reference, Guid clientId, PaymentMethod method, CancellationToken cancellationToken)
    {
        var platform = await settings.GetAsync(cancellationToken);
        var strategy = db.Database.CreateExecutionStrategy();
        var (order, previous, previousMethod) = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var order = await LoadAsync(reference, cancellationToken);
            if (order is null || order.ClientId != clientId)
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = order.Status;
            var fromMethod = order.PaymentMethod;
            if (fromMethod == method)
            {
                return (order, from, fromMethod);
            }

            if (await db.Payments.AnyAsync(p => p.OrderId == order.Id && p.Status == PaymentStatus.AwaitingConfirmation, cancellationToken))
            {
                throw ApiException.Conflict(
                    "Un paiement attend votre validation sur votre téléphone : attendez son résultat avant de changer.",
                    "payment_in_progress");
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
            order.PaymentMethod = method;
            order.Status = to;

            await db.SaveChangesAsync(cancellationToken); // Version : 409 si la commande a changé entre-temps
            await transaction.CommitAsync(cancellationToken);
            return (order, from, fromMethod);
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
                || (o.Status == OrderStatus.AwaitingPayment && o.DriverAcceptedAt <= paymentLimit
                    // paiement en cours de validation : on attend son résultat (filet de sécurité : 10 min max)
                    && !o.Payments.Any(p => p.Status == PaymentStatus.AwaitingConfirmation)))
            .Select(o => new { o.Reference, o.Status })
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

    private async Task<Order> TransitionCoreAsync(
        string reference,
        Func<Order, OrderStatus> target,
        string? reason,
        Func<Order, bool> isVisibleTo,
        OrderStatus? expectedFrom,
        string? notifyReason,
        CancellationToken cancellationToken,
        Guid? driverId = null,
        Action<Order, Delivery?, DateTime>? apply = null)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var (order, from) = await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var order = await LoadAsync(reference, cancellationToken);
            if (order is null || !isVisibleTo(order))
            {
                throw ApiException.NotFound("Commande introuvable.", "order_not_found");
            }

            var from = order.Status;
            if (expectedFrom is { } expected && from != expected)
            {
                throw ApiException.Conflict(
                    $"Action impossible : la commande est « {OrderStateMachine.Label(from)} ».", "invalid_transition");
            }

            var to = target(order);
            OrderStateMachine.EnsureCanTransition(from, to, order.PaymentMethod);

            var now = time.GetUtcNow().UtcDateTime;
            reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
            order.Status = to;
            switch (to)
            {
                case OrderStatus.AcceptedByStore:
                    order.StoreAcceptedAt = now;
                    break;
                case OrderStatus.AwaitingPayment:
                case OrderStatus.Preparing when from == OrderStatus.AcceptedByStore: // livreur trouvé (paiement à la livraison)
                    order.DriverAcceptedAt = now;
                    if (driverId is { } acceptedBy)
                    {
                        // La livraison (classe d'association commande – livreur) commence.
                        await StartDeliveryAsync(order, acceptedBy, now, cancellationToken);
                    }

                    break;
                case OrderStatus.InDelivery when order.CurrentDelivery is { IsInProgress: true } pickedUp:
                    pickedUp.Status = DeliveryStatus.PickedUp; // « J'ai récupéré la commande »
                    pickedUp.PickedUpAt = now;
                    break;
                case OrderStatus.DeliveryFailed when order.CurrentDelivery is { IsInProgress: true } failed:
                    apply?.Invoke(order, failed, now); // motif, signalement, remboursement
                    failed.Status = DeliveryStatus.Failed;
                    failed.FailedAt = now;
                    failed.Driver.IsOnMission = false;
                    break;
                case OrderStatus.Paid:
                    order.PaidAt = now;
                    break;
                case OrderStatus.ReadyForPickup:
                    order.ReadyAt = now;
                    await UpdateStorePreparationTimeAsync(order, now, cancellationToken);
                    break;
                case OrderStatus.Delivered:
                    order.DeliveredAt = now;
                    order.PaidAt ??= now; // paiement à la livraison : encaissé à la remise
                    if (order.CurrentDelivery is { IsInProgress: true } delivery)
                    {
                        apply?.Invoke(order, delivery, now); // contrôle d'âge et espèces (peut refuser : 400)
                        delivery.Status = DeliveryStatus.Delivered;
                        delivery.DeliveredAt = now;
                        delivery.CashCollected = delivery.CashToCollect is > 0;
                        delivery.Driver.DeliveriesCount++;
                        delivery.Driver.IsOnMission = false;
                        delivery.Driver.CashToRemit += OrderStateMachine.CashToCollect(order); // espèces à reverser
                        await UpdateDriverDeliveryTimeAsync(delivery, now, cancellationToken);
                    }

                    if (OrderStateMachine.CashToCollect(order) is > 0 and var cash)
                    {
                        // Espèces encaissées par le livreur : le paiement est enregistré, et compte dans ses espèces à reverser.
                        db.Payments.Add(new Payments.Payment
                        {
                            OrderId = order.Id,
                            Method = PaymentMethod.CashOnDelivery,
                            Amount = cash,
                            Status = PaymentStatus.Paid,
                            Provider = Payments.CashPayments.Provider,
                            ConfirmedAt = now,
                        });
                    }

                    break;
                case OrderStatus.RejectedByStore:
                    order.RejectionReason = reason;
                    break;
            }

            if (OrderStateMachine.ReleasesStock(to) && order.CurrentDelivery is { IsInProgress: true } abandoned)
            {
                abandoned.Status = DeliveryStatus.Abandoned; // commande annulée ou expirée pendant la mission
                abandoned.Driver.IsOnMission = false;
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

            await db.SaveChangesAsync(cancellationToken); // Version : échoue si la commande a changé entre-temps
            await transaction.CommitAsync(cancellationToken);
            foreach (var started in order.Deliveries.Where(d => d.Driver is null))
            {
                // Livraison qui vient de commencer : son livreur (nom, téléphone) pour la réponse et la diffusion.
                await db.Entry(started).Reference(d => d.Driver).Query().Include(d => d.User).LoadAsync(cancellationToken);
            }

            return (order, from);
        });

        await NotifyAsync(order, from, notifyReason, cancellationToken);
        return order;
    }

    /// <summary>Durée de préparation du magasin : moyenne de ses dernières commandes (début de préparation → prête).</summary>
    private async Task UpdateStorePreparationTimeAsync(Order order, DateTime now, CancellationToken cancellationToken)
    {
        var previous = await db.Orders.AsNoTracking()
            .Where(o => o.StoreId == order.StoreId && o.ReadyAt != null && o.Id != order.Id)
            .OrderByDescending(o => o.ReadyAt).Take(DeliveryEstimate.AverageWindow - 1)
            .Select(o => new { o.PaymentMethod, o.PaidAt, o.DriverAcceptedAt, o.ReadyAt })
            .ToListAsync(cancellationToken);
        var durations = previous
            .Select(o => o.ReadyAt!.Value - DeliveryEstimate.PreparationStart(o.PaymentMethod, o.PaidAt, o.DriverAcceptedAt))
            .Append(now - DeliveryEstimate.PreparationStart(order.PaymentMethod, order.PaidAt, order.DriverAcceptedAt))
            .Where(d => d is not null).Select(d => d!.Value);
        if (DeliveryEstimate.Average(durations) is { } minutes)
        {
            order.Store.AveragePreparationMinutes = minutes;
        }
    }

    /// <summary>Durée de livraison du livreur : moyenne de ses dernières livraisons (récupérée → livrée).</summary>
    private async Task UpdateDriverDeliveryTimeAsync(Delivery delivery, DateTime now, CancellationToken cancellationToken)
    {
        var previous = await db.Deliveries.AsNoTracking()
            .Where(d => d.DriverId == delivery.DriverId && d.Status == DeliveryStatus.Delivered && d.PickedUpAt != null && d.DeliveredAt != null)
            .OrderByDescending(d => d.DeliveredAt).Take(DeliveryEstimate.AverageWindow - 1)
            .Select(d => new { d.PickedUpAt, d.DeliveredAt })
            .ToListAsync(cancellationToken);
        var durations = previous.Select(d => d.DeliveredAt!.Value - d.PickedUpAt!.Value);
        if (delivery.PickedUpAt is { } pickedUp)
        {
            durations = durations.Append(now - pickedUp);
        }

        if (DeliveryEstimate.Average(durations) is { } minutes)
        {
            delivery.Driver.AverageDeliveryMinutes = minutes;
        }
    }

    /// <summary>Commande avec ses lignes, son magasin et son livreur (appartenance, ville, diffusion, réponse).</summary>
    private Task<Order?> LoadAsync(string reference, CancellationToken cancellationToken) =>
        db.Orders
            .Include(o => o.Lines)
            .Include(o => o.Store)
            .Include(o => o.Deliveries).ThenInclude(d => d.Driver).ThenInclude(d => d.User)
            .Include(o => o.Payments)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Reference == reference, cancellationToken);

    private Task NotifyAsync(Order order, OrderStatus? previous, string? reason, CancellationToken cancellationToken) =>
        NotifyAsync(order, order.Store, previous, reason, cancellationToken);

    private async Task NotifyAsync(Order order, Store store, OrderStatus? previous, string? reason, CancellationToken cancellationToken)
    {
        // Mission proposée (ou retirée) : seulement aux livreurs validés et disponibles de la ville du magasin.
        IReadOnlyList<Guid> missionDrivers = [];
        if (previous is not null && (order.Status == OrderStatus.AcceptedByStore) != (previous == OrderStatus.AcceptedByStore))
        {
            missionDrivers = await db.Drivers.AsNoTracking()
                .Where(d => d.CityId == store.CityId && d.Status == DriverStatus.Active && d.IsAvailable)
                .Select(d => d.UserId)
                .ToListAsync(cancellationToken);
        }

        await notifier.NotifyAsync(
            new OrderChange(order, previous, reason, store.Id, store.Name, store.Address, store.CityId, time.GetUtcNow().UtcDateTime, missionDrivers),
            cancellationToken);
    }

    /// <summary>
    /// « Me localiser » après la commande (écran 11b) : remplace la position et le repère de toutes les lignes tant que
    /// le livreur n'est pas parti avec la commande. Position hors de la zone de la ville du magasin : 400.
    /// </summary>
    public async Task<Order> UpdateDeliveryLocationAsync(
        string reference, Guid clientId, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        var order = await db.Orders
            .Include(o => o.Store).ThenInclude(s => s.City)
            .SingleOrDefaultAsync(o => o.Reference == reference && o.ClientId == clientId, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");

        if (!OrderStateMachine.CanChangeDeliveryLocation(order.Status))
        {
            throw ApiException.Conflict("Le livreur est déjà en route : l'adresse ne peut plus changer. Appelez-le si besoin.", "location_locked");
        }

        // Ville de livraison = ville du magasin.
        EnsureInZone(order.Store.City, request.Latitude, request.Longitude);

        order.DeliveryLatitude = request.Latitude;
        order.DeliveryLongitude = request.Longitude;
        order.DeliveryLandmark = string.IsNullOrWhiteSpace(request.Landmark) ? null : request.Landmark.Trim();

        await db.SaveChangesAsync(cancellationToken); // Version : 409 si la commande a changé entre-temps
        return order;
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

    private Task<string> NextReferenceAsync(CancellationToken cancellationToken) => OrderReferences.NextAsync(db, cancellationToken);
}
