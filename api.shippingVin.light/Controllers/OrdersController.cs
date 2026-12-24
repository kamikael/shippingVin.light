using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Observability;
using api.shippingVin.light.Orders;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using Serilog;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Common;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Controllers;

/// <summary>Commandes du client connecté : création depuis le panier, suivi, annulation avant paiement.</summary>
[ApiController]
[Authorize(Roles = AppRoles.Client)]
[Produces("application/json")]
[Tags("Commandes")]
public sealed class OrdersController(AppDbContext db, OrderService orders, IDiagnosticContext diagnostic) : ControllerBase
{
    private const int DefaultPageSize = 20;
    private const int MaxPageSize = 50;

    /// <summary>
    /// Passe la commande (une ligne par produit, toutes avec la même référence). Prix, frais, total et commission sont calculés ici à partir de la base ;
    /// le stock est réservé immédiatement (rendu si la commande est refusée, annulée ou expire).
    /// </summary>
    [HttpPost(ApiRoutes.Orders.Base)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderResponse>> Create(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var order = await orders.CreateAsync(User.GetUserId(), request, cancellationToken);
        using var _ = RequestLogContext.SetOrder(diagnostic, order.Reference);

        var created = await LoadMineAsync(order.Reference, cancellationToken);
        return CreatedAtAction(nameof(Get), new { reference = order.Reference }, created.ToClientResponse());
    }

    /// <summary>Mes commandes (une par panier), les plus récentes d'abord.</summary>
    [HttpGet(ApiRoutes.Orders.Mine)]
    [ProducesResponseType<PagedResponse<OrderSummaryResponse>>(StatusCodes.Status200OK)]
    public async Task<PagedResponse<OrderSummaryResponse>> GetMine(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = DefaultPageSize,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, MaxPageSize);
        var clientId = User.GetUserId();

        var query = db.Orders.AsNoTracking().Where(o => o.ClientId == clientId);
        var total = await query.Select(o => o.Reference).Distinct().CountAsync(cancellationToken);
        var items = await query
            .GroupBy(o => o.Reference)
            .Select(g => new
            {
                Reference = g.Key,
                Status = g.Max(o => o.Status),
                StoreName = g.Max(o => o.Product.Store.Name),
                Subtotal = g.Sum(o => o.Total),
                DeliveryFee = g.Max(o => o.DeliveryFee),
                ItemCount = g.Sum(o => o.Quantity),
                CreatedAt = g.Min(o => o.CreatedAt),
            })
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<OrderSummaryResponse>(
            items.Select(o => new OrderSummaryResponse(o.Reference, o.Status, o.StoreName!, o.Subtotal + o.DeliveryFee, o.ItemCount, o.CreatedAt)).ToList(),
            page, pageSize, total);
    }

    /// <summary>Détail et suivi d'une de mes commandes (404 si elle appartient à un autre client).</summary>
    [HttpGet(ApiRoutes.Orders.ById)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<OrderResponse> Get(string reference, CancellationToken cancellationToken) =>
        (await LoadMineAsync(reference, cancellationToken)).ToClientResponse();

    /// <summary>
    /// « Me localiser » depuis le suivi (écran 11b) : position et repère indiqués ou corrigés, jusqu'au départ du livreur
    /// (sinon 409 « location_locked »).
    /// </summary>
    [HttpPut(ApiRoutes.Orders.Location)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<OrderResponse> SetLocation(string reference, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        await orders.UpdateDeliveryLocationAsync(reference, User.GetUserId(), request, cancellationToken);
        return (await LoadMineAsync(reference, cancellationToken)).ToClientResponse();
    }

    /// <summary>Annulation par le client, possible seulement avant paiement (sinon 409). Le stock réservé est rendu.</summary>
    [HttpPost(ApiRoutes.Orders.Cancel)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<OrderResponse> Cancel(
        string reference,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelOrderRequest? request,
        CancellationToken cancellationToken)
    {
        var clientId = User.GetUserId();
        await orders.TransitionAsync(reference, OrderStatus.Cancelled, request?.Reason,
            order => order.ClientId == clientId, cancellationToken);

        return (await LoadMineAsync(reference, cancellationToken)).ToClientResponse();
    }

    /// <summary>
    /// Passe de Mobile Money au paiement à la livraison (ou inversement) tant que la commande n'est pas payée
    /// (sinon 409 « payment_method_locked »). En attente de paiement, passer à la livraison lance la préparation.
    /// </summary>
    [HttpPost(ApiRoutes.Orders.PaymentMethod)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<OrderResponse> ChangePaymentMethod(string reference, ChangePaymentMethodRequest request, CancellationToken cancellationToken)
    {
        await orders.ChangePaymentMethodAsync(reference, User.GetUserId(), request.PaymentMethod, cancellationToken);
        return (await LoadMineAsync(reference, cancellationToken)).ToClientResponse();
    }

    private async Task<OrderGroup> LoadMineAsync(string reference, CancellationToken cancellationToken)
    {
        var clientId = User.GetUserId();
        var rows = await db.Orders.AsNoTracking()
            .Include(o => o.Product).ThenInclude(p => p.Store)
            .Where(o => o.Reference == reference && o.ClientId == clientId)
            .ToListAsync(cancellationToken);

        return rows.Count == 0
            ? throw ApiException.NotFound("Commande introuvable.", "order_not_found")
            : new OrderGroup(rows);
    }
}
