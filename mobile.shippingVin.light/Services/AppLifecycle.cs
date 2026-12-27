namespace mobile.shippingVin.light.Services;

/// <summary>Retour de l'app au premier plan (écran rallumé, retour depuis une autre app) : les écrans relisent leurs données.</summary>
public static class AppLifecycle
{
    public static event EventHandler? Resumed;

    public static void RaiseResumed() => Resumed?.Invoke(null, EventArgs.Empty);
}
