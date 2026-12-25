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
}
