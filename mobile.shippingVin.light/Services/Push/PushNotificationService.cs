using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Auth;
using mobile.shippingVin.light.Shells;
using mobile.shippingVin.light.ViewModels.Orders;
using mobile.shippingVin.light.ViewModels.StoreOrders;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Contracts.Devices;
using shared.shippingVin.light.Enums;
#if FIREBASE
using Plugin.Firebase.CloudMessaging;
#endif

namespace mobile.shippingVin.light.Services.Push;

/// <summary>
/// Notifications push (app fermée ou en arrière-plan) : après chaque connexion, demande l'autorisation et envoie le jeton
/// FCM du téléphone à l'API (et à chaque nouveau jeton) ; à la déconnexion, le retire. Au toucher d'une notification,
/// ouvre le bon écran (suivi ou paiement de la commande, détail côté magasin, mission côté livreur), une fois l'espace
/// de l'utilisateur affiché. Sans configuration Firebase (google-services.json absent), ne fait rien.
/// </summary>
public sealed class PushNotificationService(IDevicesApi devices, AuthSession session, IPreferences preferences, ILogger<PushNotificationService> logger)
{
    private const string TokenKey = "push.token";

    private IDictionary<string, string>? _pendingTap;
    private bool _started;

    /// <summary>Au démarrage de l'app : écoute les nouveaux jetons et les notifications touchées (même app fermée).</summary>
    public void Start()
    {
        if (_started)
        {
            return;
        }

        _started = true;
#if FIREBASE
        try
        {
            CrossFirebaseCloudMessaging.Current.TokenChanged += async (_, e) => await SendTokenAsync(e.Token);
            CrossFirebaseCloudMessaging.Current.NotificationTapped += (_, e) =>
                MainThread.BeginInvokeOnMainThread(async () => await OpenAsync(e.Notification.Data));
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Notifications push indisponibles (Firebase non démarré).");
        }
#endif
    }

    /// <summary>Espace de l'utilisateur affiché : autorisation, jeton envoyé à l'API, notification touchée en attente ouverte.</summary>
    public async Task SignedInAsync()
    {
        if (_pendingTap is { } pending)
        {
            _pendingTap = null;
            await OpenAsync(pending);
        }

#if FIREBASE
        try
        {
            if (DeviceInfo.Platform == Microsoft.Maui.Devices.DevicePlatform.Android && DeviceInfo.Version.Major >= 13
                && await MainThread.InvokeOnMainThreadAsync(Permissions.RequestAsync<Permissions.PostNotifications>) != PermissionStatus.Granted)
            {
                logger.LogInformation("Notifications refusées par l'utilisateur.");
                return;
            }

            await CrossFirebaseCloudMessaging.Current.CheckIfValidAsync();
            await SendTokenAsync(await CrossFirebaseCloudMessaging.Current.GetTokenAsync());
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Jeton de notification non enregistré.");
        }
#else
        await Task.CompletedTask;
#endif
    }

    /// <summary>Déconnexion (avant de révoquer la session) : ce téléphone ne reçoit plus les notifications du compte.</summary>
    public async Task SigningOutAsync()
    {
        var token = preferences.Get<string?>(TokenKey, null);
        preferences.Remove(TokenKey);
        if (token is null)
        {
            return;
        }

        try
        {
            await devices.UnregisterAsync(token);
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            // Hors ligne : le jeton sera rattaché au prochain compte connecté sur ce téléphone, ou supprimé par Firebase.
            logger.LogInformation(ex, "Appareil non retiré (hors ligne).");
        }
    }

    private async Task SendTokenAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || !await session.IsSignedInAsync())
        {
            return;
        }

        try
        {
            var platform = DeviceInfo.Platform == Microsoft.Maui.Devices.DevicePlatform.iOS ? shared.shippingVin.light.Enums.DevicePlatform.iOS
                : shared.shippingVin.light.Enums.DevicePlatform.Android;
            await devices.RegisterAsync(new RegisterDeviceRequest(token, platform, AppInfo.Current.VersionString));
            preferences.Set(TokenKey, token);
        }
        catch (Exception ex) when (ApiErrors.Describe(ex) is not null || ApiErrors.IsCancellation(ex))
        {
            logger.LogInformation(ex, "Jeton de notification non envoyé (réessayé à la prochaine ouverture).");
        }
    }

    /// <summary>Notification touchée : écran de la commande ou de la mission, dans l'espace de l'utilisateur.</summary>
    private async Task OpenAsync(IDictionary<string, string>? data)
    {
        if (data is null || !data.TryGetValue(PushData.Type, out var type))
        {
            return;
        }

        var shell = Shell.Current;
        if (shell is null or AuthShell)
        {
            _pendingTap = data; // app lancée par la notification : ouverte quand l'espace sera affiché
            return;
        }

        var reference = data.TryGetValue(PushData.Reference, out var r) ? Uri.EscapeDataString(r) : null;
        try
        {
            switch (type)
            {
                case PushData.ClientOrder when shell is ClientShell && reference is not null:
                    var route = WaitsForPayment(data) ? Routes.OrderWaiting : Routes.OrderTracking;
                    await shell.GoToAsync($"//client-orders/{route}?{OrderLiveViewModel.ReferenceParameter}={reference}");
                    break;
                case PushData.StoreOrder when shell is StoreShell && reference is not null:
                    await shell.GoToAsync($"//store-orders/{Routes.StoreOrderDetail}?{StoreOrderDetailViewModel.ReferenceParameter}={reference}");
                    break;
                case PushData.Mission when shell is DriverShell && reference is not null:
                    await shell.GoToAsync($"//driver-missions/{Routes.Mission}?{ViewModels.Driver.MissionViewModel.ReferenceParameter}={reference}");
                    break;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Écran de la notification introuvable ({Type}).", type);
        }
    }

    /// <summary>Mobile Money pas encore payé : écran 08b (paiement) ; sinon le suivi (même règle que « Mes commandes »).</summary>
    private static bool WaitsForPayment(IDictionary<string, string> data) =>
        data.TryGetValue(PushData.Status, out var s) && Enum.TryParse<OrderStatus>(s, out var status)
        && data.TryGetValue(PushData.PaymentMethod, out var p) && Enum.TryParse<PaymentMethod>(p, out var method)
        && OrderTexts.IsMobileMoney(method) && status is OrderStatus.Placed or OrderStatus.AcceptedByStore or OrderStatus.AwaitingPayment;
}
