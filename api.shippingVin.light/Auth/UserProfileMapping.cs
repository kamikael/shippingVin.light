using api.shippingVin.light.Data;
using api.shippingVin.light.Data.Identity;
using Microsoft.EntityFrameworkCore;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Auth;

public static class UserProfileMapping
{
    /// <summary>Charge la ville du compte (nom renvoyé dans le profil) si elle ne l'est pas déjà.</summary>
    public static async Task LoadCityAsync(this AppDbContext db, AppUser user, CancellationToken cancellationToken = default)
    {
        if (user.CityId is not null && user.City is null)
        {
            await db.Entry(user).Reference(u => u.City).LoadAsync(cancellationToken);
        }
    }

    /// <summary>
    /// Profil complet renvoyé à l'app : ville chargée et badge « Âge vérifié » (au moins une commande de ce client remise
    /// après contrôle de la pièce ; calculé, rien n'est stocké).
    /// </summary>
    public static async Task<UserProfileResponse> ProfileAsync(this AppDbContext db, AppUser user, IEnumerable<string> roles,
        CancellationToken cancellationToken = default)
    {
        await db.LoadCityAsync(user, cancellationToken);
        var ageVerified = await db.Deliveries.AnyAsync(
            d => d.Order.ClientId == user.Id && d.Status == DeliveryStatus.Delivered && d.AgeVerified, cancellationToken);
        return user.ToProfile(roles) with { AgeVerified = ageVerified };
    }

    /// <summary>Le nom de la ville n'est renseigné que si <see cref="AppUser.City"/> est chargée (LoadCityAsync).</summary>
    public static UserProfileResponse ToProfile(this AppUser user, IEnumerable<string> roles) => new(
        user.Id,
        user.FullName,
        user.Email,
        user.PhoneNumber,
        user.DateOfBirth,
        roles.Select(r => Enum.TryParse<UserRole>(r, out var role) ? role : (UserRole?)null)
            .OfType<UserRole>()
            .ToList(),
        user.CreatedAt,
        user.CityId,
        user.City?.Name);
}
