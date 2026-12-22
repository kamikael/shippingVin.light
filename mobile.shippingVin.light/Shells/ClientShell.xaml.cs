using mobile.shippingVin.light.Services.Cart;

namespace mobile.shippingVin.light.Shells;

public partial class ClientShell : Shell
{
    private readonly CartState _cart;

    public ClientShell(CartState cart, CartService cartService)
    {
        InitializeComponent();
        _cart = cart;
        cartService.Load(); // panier enregistré au dernier lancement : compteur à jour dès l'ouverture
        CartTab.Title = cart.TabTitle;
        cart.Changed += OnCartChanged;
    }

    /// <summary>« Panier (2) » : compteur dans le titre de l'onglet (pas de pastille dans les onglets Shell).</summary>
    private void OnCartChanged(object? sender, EventArgs e) => CartTab.Title = _cart.TabTitle;

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null)
        {
            _cart.Changed -= OnCartChanged; // Shell remplacé (déconnexion) : pas de fuite
        }
    }
}
