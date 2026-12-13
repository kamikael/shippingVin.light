using api.shippingVin.light.Data.Identity;
using shared.shippingVin.light.Contracts.Auth;
using shared.shippingVin.light.Enums;

namespace api.shippingVin.light.Auth;

public static class UserProfileMapping
{
    public static UserProfileResponse ToProfile(this AppUser user, IEnumerable<string> roles) => new(
        user.Id,
        user.FullName,
        user.Email,
        user.PhoneNumber,
        user.DateOfBirth,
        roles.Select(r => Enum.TryParse<UserRole>(r, out var role) ? role : (UserRole?)null)
            .OfType<UserRole>()
            .ToList(),
        user.CreatedAt);
}
