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
    /// Passe la commande. Prix, frais, total et commission sont calculés ici à partir de la base ;
    /// le stock est réservé immédiatement (rendu si la commande est refusée, annulée ou expire).
    /// </summary>
    [HttpPost(ApiRoutes.Orders.Base)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OrderResponse>> Create(CreateOrderRequest request, CancellationToken cancellationToken)
    {
        var order = await orders.CreateAsync(User.GetUserId(), request, cancellationToken);
        using var _ = RequestLogContext.SetOrder(diagnostic, order.Id);

        var created = await LoadMineAsync(order.Id, cancellationToken);
        return CreatedAtAction(nameof(Get), new { id = order.Id }, created.ToClientResponse());
    }

    /// <summary>Mes commandes, les plus récentes d'abord.</summary>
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
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrderSummaryResponse(
                o.Id, o.Reference, o.Status, o.Store.Name, o.Total, o.Lines.Sum(l => l.Quantity), o.CreatedAt))
            .ToListAsync(cancellationToken);

        return new PagedResponse<OrderSummaryResponse>(items, page, pageSize, total);
    }

    /// <summary>Détail et suivi d'une de mes commandes (404 si elle appartient à un autre client).</summary>
    [HttpGet(ApiRoutes.Orders.ById)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<OrderResponse> Get(Guid id, CancellationToken cancellationToken)
    {
        using var _ = RequestLogContext.SetOrder(diagnostic, id);
        return (await LoadMineAsync(id, cancellationToken)).ToClientResponse();
    }

    /// <summary>
    /// « Me localiser » depuis le suivi (écran 11b) : position et repère indiqués ou corrigés, jusqu'au départ du livreur
    /// (sinon 409 « location_locked »).
    /// </summary>
    [HttpPut(ApiRoutes.Orders.Location)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<OrderResponse> SetLocation(Guid id, UpdateDeliveryLocationRequest request, CancellationToken cancellationToken)
    {
        using var _ = RequestLogContext.SetOrder(diagnostic, id);
        await orders.UpdateDeliveryLocationAsync(id, User.GetUserId(), request, cancellationToken);
        return (await LoadMineAsync(id, cancellationToken)).ToClientResponse();
    }

    /// <summary>Annulation par le client, possible seulement avant paiement (sinon 409). Le stock réservé est rendu.</summary>
    [HttpPost(ApiRoutes.Orders.Cancel)]
    [ProducesResponseType<OrderResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<OrderResponse> Cancel(
        Guid id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] CancelOrderRequest? request,
        CancellationToken cancellationToken)
    {
        using var _ = RequestLogContext.SetOrder(diagnostic, id);
        var clientId = User.GetUserId();

        await orders.TransitionAsync(id, OrderStatus.Cancelled, clientId, request?.Reason,
            order => order.ClientId == clientId, cancellationToken);

        return (await LoadMineAsync(id, cancellationToken)).ToClientResponse();
    }

    private async Task<Order> LoadMineAsync(Guid id, CancellationToken cancellationToken)
    {
        var clientId = User.GetUserId();
        return await db.Orders.AsNoTracking()
            .Include(o => o.Store)
            .Include(o => o.Lines)
            .Include(o => o.History)
            .AsSplitQuery()
            .SingleOrDefaultAsync(o => o.Id == id && o.ClientId == clientId, cancellationToken)
            ?? throw ApiException.NotFound("Commande introuvable.", "order_not_found");
    }
}
