using Microsoft.Extensions.Logging;

namespace mobile.shippingVin.light.Services.Location;

public enum LocateStatus
{
    Found,

    /// <summary>Permission refusée : saisie manuelle (repère texte).</summary>
    Denied,

    /// <summary>Localisation désactivée sur le téléphone.</summary>
    Disabled,

    /// <summary>Pas de position dans le délai (intérieur, GPS lent…).</summary>
    Unavailable,
}

public sealed record LocateResult(LocateStatus Status, double Latitude = 0, double Longitude = 0)
{
    /// <summary>Message à afficher sous le bouton quand la position n'a pas été trouvée.</summary>
    public string? Message => Status switch
    {
        LocateStatus.Denied => "Localisation refusée : indiquez un repère, le livreur vous appellera. Vous pouvez l'autoriser dans les réglages du téléphone.",
        LocateStatus.Disabled => "La localisation du téléphone est désactivée. Activez-la ou indiquez un repère.",
        LocateStatus.Unavailable => "Position introuvable pour le moment. Réessayez près d'une fenêtre ou indiquez un repère.",
        _ => null,
    };
}

/// <summary>« Me localiser » : permission (expliquée avant la demande), position GPS, nom du lieu.</summary>
public interface ILocationService
{
    Task<LocateResult> LocateAsync(CancellationToken cancellationToken = default);

    /// <summary>« Akwa, près de la rue Joss » ; null si le téléphone ne sait pas nommer le lieu (hors ligne…).</summary>
    Task<string?> DescribeAsync(double latitude, double longitude, CancellationToken cancellationToken = default);
}

public sealed class LocationService(IGeolocation geolocation, IGeocoding geocoding, ILogger<LocationService> logger) : ILocationService
{
    /// <summary>Précision moyenne (≈ 30 à 500 m) : rapide et suffisante, le client ajuste ensuite l'épingle.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    public async Task<LocateResult> LocateAsync(CancellationToken cancellationToken = default)
    {
        if (!await EnsurePermissionAsync())
        {
            return new LocateResult(LocateStatus.Denied);
        }

        try
        {
            var location = await geolocation.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, Timeout), cancellationToken)
                ?? await geolocation.GetLastKnownLocationAsync();
            return location is null
                ? new LocateResult(LocateStatus.Unavailable)
                : new LocateResult(LocateStatus.Found, location.Latitude, location.Longitude);
        }
        catch (FeatureNotEnabledException)
        {
            return new LocateResult(LocateStatus.Disabled);
        }
        catch (PermissionException)
        {
            return new LocateResult(LocateStatus.Denied);
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or OperationCanceledException or InvalidOperationException)
        {
            logger.LogDebug(ex, "Position non obtenue.");
            return new LocateResult(LocateStatus.Unavailable);
        }
    }

    public async Task<string?> DescribeAsync(double latitude, double longitude, CancellationToken cancellationToken = default)
    {
        try
        {
            var lookup = geocoding.GetPlacemarksAsync(latitude, longitude);
            var finished = await Task.WhenAny(lookup, Task.Delay(Timeout, cancellationToken));
            if (finished != lookup)
            {
                return null;
            }

            var place = (await lookup)?.FirstOrDefault();
            if (place is null)
            {
                return null;
            }

            var area = FirstNonEmpty(place.SubLocality, place.Locality, place.SubAdminArea);
            var street = place.Thoroughfare;
            return (area, street) switch
            {
                (not null, { Length: > 0 }) => $"{area}, près de {street}",
                (not null, _) => area,
                (null, { Length: > 0 }) => $"Près de {street}",
                _ => null,
            };
        }
        catch (Exception ex)
        {
            // Géocodage best-effort : sans réseau ou service, on affiche seulement « Position trouvée ».
            logger.LogDebug(ex, "Lieu non nommé.");
            return null;
        }
    }

    /// <summary>Explique pourquoi avant la demande système ; refus définitif → false (saisie manuelle).</summary>
    private static async Task<bool> EnsurePermissionAsync()
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status == PermissionStatus.Granted)
        {
            return true;
        }

        if (status == PermissionStatus.Denied && DeviceInfo.Platform == DevicePlatform.iOS)
        {
            return false; // iOS ne redemande jamais : réglages du téléphone
        }

        var page = Shell.Current?.CurrentPage;
        if (page is not null)
        {
            var proceed = await page.DisplayAlertAsync(
                "Votre position",
                "BOIT EXPRESS utilise votre position seulement pour que le livreur trouve votre porte. Elle n'est ni suivie ni partagée en dehors de vos livraisons.",
                "Continuer",
                "Plus tard");
            if (!proceed)
            {
                return false;
            }
        }

        status = await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.LocationWhenInUse>);
        return status == PermissionStatus.Granted;
    }

    private static string? FirstNonEmpty(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}
