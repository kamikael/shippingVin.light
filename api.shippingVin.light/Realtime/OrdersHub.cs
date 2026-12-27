using api.shippingVin.light.Auth;
using api.shippingVin.light.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Constants;

namespace api.shippingVin.light.Realtime;

/// <summary>
/// Hub temps réel des commandes (<see cref="HubEvents.HubPath"/>). Le serveur seul envoie des événements ;
/// à la connexion, chaque compte rejoint ses groupes :
/// - tout compte : son groupe utilisateur (le client suit ses commandes, écran 08b) ;
/// - magasin : le groupe de son magasin (nouvelles commandes, changements) ;
/// - livreur : le groupe des livreurs de sa ville (missions proposées) ;
/// - admin : le groupe des administrateurs (alertes de paiement).
/// Un écran de suivi rejoint aussi le groupe de sa commande (<see cref="JoinOrder"/>), seulement si le compte y a droit :
/// son client, son magasin, son livreur ou un administrateur.
/// Jeton JWT : en-tête Authorization ou paramètre « access_token » (WebSocket).
/// </summary>
[Authorize]
public sealed class OrdersHub(AppDbContext db) : Hub
{
    public override async Task OnConnectedAsync()
    {
        var user = Context.User!;
        var userId = user.GetUserId();
        await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Groups.User(userId));

        if (user.IsInRole(AppRoles.Store))
        {
            var storeId = await db.Stores.AsNoTracking().Where(s => s.OwnerId == userId).Select(s => (Guid?)s.Id).SingleOrDefaultAsync();
            if (storeId is { } id)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Groups.Store(id));
            }
        }

        if (user.IsInRole(AppRoles.Admin))
        {
            await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Groups.Admins); // alertes de paiement
        }

        if (user.IsInRole(AppRoles.Driver))
        {
            var cityId = await db.Users.AsNoTracking().Where(u => u.Id == userId).Select(u => u.CityId).SingleOrDefaultAsync();
            if (cityId is { } id)
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Groups.CityDrivers(id));
            }
        }

        await base.OnConnectedAsync();
    }

    /// <summary>
    /// Suivre une commande : rejoint son groupe si le compte y a droit (client de la commande, son magasin, son livreur,
    /// administrateur). Sinon <see cref="HubException"/> « Commande introuvable » : on ne révèle pas qu'elle existe.
    /// </summary>
    public async Task JoinOrder(string reference)
    {
        var user = Context.User!;
        var userId = user.GetUserId();
        var order = await db.Orders.AsNoTracking()
            .Where(o => o.Reference == reference)
            .Select(o => new { o.ClientId, o.DriverId, StoreOwnerId = o.Store.OwnerId })
            .SingleOrDefaultAsync();

        var allowed = order is not null
            && (user.IsInRole(AppRoles.Admin)
                || (user.IsInRole(AppRoles.Client) && order.ClientId == userId)
                || (user.IsInRole(AppRoles.Store) && order.StoreOwnerId == userId)
                || (user.IsInRole(AppRoles.Driver) && order.DriverId == userId));
        if (!allowed)
        {
            throw new HubException("Commande introuvable.");
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, HubEvents.Groups.Order(reference));
    }

    public Task LeaveOrder(string reference) =>
        Groups.RemoveFromGroupAsync(Context.ConnectionId, HubEvents.Groups.Order(reference));

    /// <summary>
    /// Jeton JWT des WebSockets : le navigateur et SignalR le passent dans l'URL du hub (« access_token »), pas dans
    /// l'en-tête. À brancher sur <c>JwtBearerEvents.OnMessageReceived</c>.
    /// </summary>
    public static Task ReadTokenFromQuery(Microsoft.AspNetCore.Authentication.JwtBearer.MessageReceivedContext context)
    {
        var token = context.Request.Query["access_token"];
        if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(HubEvents.HubPath))
        {
            context.Token = token;
        }

        return Task.CompletedTask;
    }
}
