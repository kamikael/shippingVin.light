using admin.shippingVin.light.Services;
using shared.shippingVin.light.Contracts.Stores;

namespace api.shippingVin.light.Tests.Admin;

public sealed class StoreDecisionsTests
{
    [Theory]
    [InlineData(null, null, null)]
    [InlineData(null, "texte sans motif choisi", null)]
    [InlineData(StoreDecisions.OtherReason, null, null)]
    [InlineData(StoreDecisions.OtherReason, "   ", null)]
    [InlineData(StoreDecisions.OtherReason, " Adresse introuvable ", "Adresse introuvable")]
    [InlineData(StoreRejectionReasons.UnreadableDocument, null, "Document illisible")]
    [InlineData(StoreRejectionReasons.UnreadableDocument, "registre flou", "Document illisible : registre flou")]
    public void Reason_is_required_and_composed_from_choice_and_details(string? choice, string? details, string? expected) =>
        Assert.Equal(expected, StoreDecisions.ComposeReason(choice, details));

    [Fact]
    public void Composed_reasons_fit_the_api_limit()
    {
        var longest = StoreDecisions.ComposeReason(StoreRejectionReasons.Predefined.MaxBy(r => r.Length), new string('x', 200));
        Assert.True(longest!.Length <= StoreDecisions.MaxReasonLength);
    }
}
