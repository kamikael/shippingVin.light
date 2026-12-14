namespace mobile.shippingVin.light.Configuration;

/// <summary>
/// Adresse de l'API selon la configuration de compilation.
/// - Debug : API lancée en local avec le profil « http » (port 5046). L'émulateur Android joint le PC via 10.0.2.2,
///   le simulateur iOS via localhost. Sur un téléphone réel, remplacer par l'adresse IP du PC sur le Wi-Fi.
/// - Release : API de production (HTTPS uniquement).
/// </summary>
public static class ApiConfiguration
{
#if DEBUG
    public static string BaseUrl =>
        DeviceInfo.Platform == DevicePlatform.Android ? "http://10.0.2.2:5046" : "http://localhost:5046";
#else
    // À confirmer avec le déploiement (domaine définitif).
    public const string BaseUrl = "https://api.boitexpress.cm";
#endif

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
}
