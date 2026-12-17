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
