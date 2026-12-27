using mobile.shippingVin.light.Services.Orders;

namespace mobile.shippingVin.light.Shells;

public partial class StoreShell : Shell
{
    private readonly NewOrderAlert _alert;

    public StoreShell(NewOrderAlert alert)
    {
        InitializeComponent();
        _alert = alert;
        alert.Changed += OnCountChanged;
        _ = alert.StartAsync(); // son + vibration à chaque nouvelle commande, compteur de l'onglet
    }

    /// <summary>« Commandes (3) » : commandes à accepter dans le titre de l'onglet.</summary>
    private void OnCountChanged(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(() => OrdersTab.Title = _alert.NewCount > 0 ? $"Commandes ({_alert.NewCount})" : "Commandes");

    protected override void OnHandlerChanging(HandlerChangingEventArgs args)
    {
        base.OnHandlerChanging(args);
        if (args.NewHandler is null)
        {
            _alert.Changed -= OnCountChanged; // Shell remplacé (déconnexion)
        }
    }
}
