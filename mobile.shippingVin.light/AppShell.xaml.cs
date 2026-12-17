namespace mobile.shippingVin.light;

public partial class AppShell : Shell
{
    public AppShell()
    {
        InitializeComponent();

        // Espace magasin. Provisoire : les onglets MagasinShell (Tableau, Commandes, Produits, Ventes, Profil)
        // arrivent avec le Shell par rôle ; en attendant ces écrans s'ouvrent par leur route.
        Routing.RegisterRoute(Routes.StoreProducts, typeof(Pages.Store.StoreProductsPage));
        Routing.RegisterRoute(Routes.StoreProductForm, typeof(Pages.Store.StoreProductFormPage));
    }
}
