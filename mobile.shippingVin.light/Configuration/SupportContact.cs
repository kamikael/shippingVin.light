namespace mobile.shippingVin.light.Configuration;

/// <summary>Contact du support BOIT EXPRESS (mot de passe oublié, aide).</summary>
public static class SupportContact
{
    // TODO: adresse définitive du support à confirmer avant la mise en production.
    public const string Email = "support@boitexpress.cm";

    /// <summary>Ouvre l'application e-mail de l'appareil vers le support.</summary>
    public static async Task WriteAsync(string subject)
    {
        try
        {
            await Launcher.Default.OpenAsync(new Uri($"mailto:{Email}?subject={Uri.EscapeDataString(subject)}"));
        }
        catch (Exception) // pas d'application e-mail (ActivityNotFoundException sur Android, etc.)
        {
            await Shell.Current.DisplayAlertAsync("Support", $"Écrivez-nous à {Email}.", "OK");
        }
    }
}
