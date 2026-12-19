using shared.shippingVin.light.Diagnostics;

namespace api.shippingVin.light.Tests.Shared;

public class AnonymousUserIdTests
{
    [Fact]
    public void Same_user_always_gets_the_same_id()
    {
        var userId = Guid.NewGuid();

        Assert.Equal(AnonymousUserId.For(userId), AnonymousUserId.For(userId));
    }

    [Fact]
    public void Id_is_short_hex_and_does_not_reveal_the_account_id()
    {
        var userId = Guid.NewGuid();

        var anonymous = AnonymousUserId.For(userId);

        Assert.Matches("^[0-9a-f]{16}$", anonymous);
        Assert.DoesNotContain(anonymous, userId.ToString("N"));
    }

    [Fact]
    public void Different_users_get_different_ids()
    {
        Assert.NotEqual(AnonymousUserId.For(Guid.NewGuid()), AnonymousUserId.For(Guid.NewGuid()));
    }
}
