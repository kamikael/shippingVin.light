namespace mobile.shippingVin.light.Shells;

public partial class AuthShell : Shell
{
    public AuthShell()
    {
        InitializeComponent();
    }

    /// <summary>Ouvre directement l'écran 04 (client connecté sans ville).</summary>
    public AuthShell WithCityOnboarding()
    {
        CurrentItem = CityItem;
        return this;
    }
}
