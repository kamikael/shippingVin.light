using shared.shippingVin.light.Contracts.Addresses;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Geo;

namespace api.shippingVin.light.Tests.Shared;

public sealed class DeliveryZoneTests
{
    private const double DoualaLat = 4.0511, DoualaLng = 9.7679;

    [Fact]
    public void Distance_between_douala_and_yaounde_is_about_200_km()
    {
        var km = DeliveryZone.DistanceKm(DoualaLat, DoualaLng, 3.8480, 11.5021);

        Assert.InRange(km, 190, 200);
    }

    [Fact]
    public void Same_point_is_at_zero_km() =>
        Assert.Equal(0, DeliveryZone.DistanceKm(DoualaLat, DoualaLng, DoualaLat, DoualaLng), 6);

    [Theory]
    [InlineData(4.0469, 9.7016, true)] // Akwa
    [InlineData(4.0900, 9.7400, true)] // Bonamoussadi
    [InlineData(4.2600, 9.7679, true)] // ~23 km au nord
    [InlineData(4.3000, 9.7679, false)] // ~28 km au nord
    [InlineData(3.8480, 11.5021, false)] // Yaoundé
    public void Zone_is_a_circle_around_the_city_center(double lat, double lng, bool inside) =>
        Assert.Equal(inside, DeliveryZone.Contains(DoualaLat, DoualaLng, 25, lat, lng));

    [Fact]
    public void Longest_landmark_fits_in_an_order()
    {
        var landmark = AddressText.Landmark(
            new string('q', AddressText.DistrictMaxLength),
            new string('r', AddressText.StreetMaxLength),
            new string('p', AddressText.DetailsMaxLength));

        Assert.True(landmark.Length <= api.shippingVin.light.Orders.Order.LandmarkMaxLength);
    }

    [Fact]
    public void Landmark_without_details_has_no_dash() =>
        Assert.Equal("Bonanjo, avenue de Gaulle", AddressText.Landmark(" Bonanjo ", "avenue de Gaulle ", "  "));

    [Theory]
    [InlineData("Akwa, près de la rue Joss", "portail bleu", "Akwa, près de la rue Joss — portail bleu")]
    [InlineData(null, "face pharmacie du Rond-point", "face pharmacie du Rond-point")]
    [InlineData(" Akwa ", "  ", "Akwa")]
    [InlineData(null, null, null)]
    public void Delivery_landmark_combines_place_and_details(string? place, string? details, string? expected) =>
        Assert.Equal(expected, DeliveryLandmark.Compose(place, details));

    [Fact]
    public void Delivery_landmark_keeps_details_and_fits_the_order_column()
    {
        var details = new string('p', DeliveryLandmark.DetailsMaxLength);
        var landmark = DeliveryLandmark.Compose(new string('l', 300), details)!;

        Assert.Equal(DeliveryLandmark.MaxLength, landmark.Length);
        Assert.EndsWith(details, landmark);
        Assert.Equal(api.shippingVin.light.Orders.Order.LandmarkMaxLength, DeliveryLandmark.MaxLength);
    }
}
