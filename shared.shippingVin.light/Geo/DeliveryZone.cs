namespace shared.shippingVin.light.Geo;

/// <summary>
/// Zone de livraison d'une ville : un cercle autour de son centre (rayon réglé par l'admin, écran A6).
/// Même calcul dans l'API (contrôle) et dans l'app (message avant l'envoi).
/// </summary>
public static class DeliveryZone
{
    /// <summary>Rayon d'une nouvelle ville (km).</summary>
    public const int DefaultRadiusKm = 25;

    public const int MinRadiusKm = 1;
    public const int MaxRadiusKm = 100;

    private const double EarthRadiusKm = 6371.0;

    /// <summary>Distance à vol d'oiseau (formule de haversine), en km.</summary>
    public static double DistanceKm(double latitude1, double longitude1, double latitude2, double longitude2)
    {
        var dLat = ToRadians(latitude2 - latitude1);
        var dLon = ToRadians(longitude2 - longitude1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
              + Math.Cos(ToRadians(latitude1)) * Math.Cos(ToRadians(latitude2)) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        return 2 * EarthRadiusKm * Math.Asin(Math.Min(1, Math.Sqrt(a)));
    }

    /// <summary>La position est-elle à moins de <paramref name="radiusKm"/> du centre de la ville ?</summary>
    public static bool Contains(double centerLatitude, double centerLongitude, int radiusKm, double latitude, double longitude) =>
        DistanceKm(centerLatitude, centerLongitude, latitude, longitude) <= radiusKm;

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
}
