using api.shippingVin.light.Data;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Devices;

namespace api.shippingVin.light.Devices;

/// <summary>Jetons FCM des téléphones : enregistrés à chaque connexion, retirés à la déconnexion.</summary>
public sealed class DeviceService(AppDbContext db, TimeProvider time)
{
    /// <summary>
    /// Enregistre ou met à jour ce téléphone pour l'utilisateur. Un jeton déjà connu (même téléphone, peut-être avec un
    /// autre compte avant) est rattaché à cet utilisateur : jamais deux lignes pour un jeton.
    /// </summary>
    public async Task RegisterAsync(Guid userId, RegisterDeviceRequest request, CancellationToken cancellationToken)
    {
        var token = request.FcmToken.Trim();
        var device = await db.Devices.SingleOrDefaultAsync(d => d.FcmToken == token, cancellationToken);
        if (device is null)
        {
            device = new Device { FcmToken = token };
            db.Devices.Add(device);
        }

        device.UserId = userId;
        device.Platform = request.Platform;
        device.AppVersion = string.IsNullOrWhiteSpace(request.AppVersion) ? null : request.AppVersion.Trim();
        device.LastActiveAt = time.GetUtcNow().UtcDateTime;

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException) when (db.Entry(device).State == EntityState.Added)
        {
            // Même jeton envoyé deux fois en même temps : l'autre requête l'a créé, on met simplement à jour.
            db.Entry(device).State = EntityState.Detached;
            await db.Devices.Where(d => d.FcmToken == token).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.UserId, userId)
                .SetProperty(d => d.Platform, request.Platform)
                .SetProperty(d => d.LastActiveAt, time.GetUtcNow().UtcDateTime), cancellationToken);
        }
    }

    /// <summary>Déconnexion : ce téléphone ne reçoit plus rien pour ce compte. Sans effet si le jeton est inconnu.</summary>
    public Task UnregisterAsync(Guid userId, string token, CancellationToken cancellationToken) =>
        db.Devices.Where(d => d.FcmToken == token && d.UserId == userId).ExecuteDeleteAsync(cancellationToken);
}
