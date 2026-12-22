using mobile.shippingVin.light.Services.Auth;

namespace mobile.shippingVin.light.Services.Cart;

/// <summary>
/// Nombre d'articles du panier, affiché dans l'onglet « Panier (2) » (écran 05).
/// Le panier lui-même (écran 08) mettra ce compteur à jour avec <see cref="SetItemCount"/>.
/// </summary>
public sealed class CartState
{
    public int ItemCount { get; private set; }

    public event EventHandler? Changed;

    /// <summary>« Panier » ou « Panier (2) » : la maquette affiche le compteur dans le titre de l'onglet.</summary>
    public string TabTitle => ItemCount > 0 ? $"Panier ({ItemCount})" : "Panier";

    public void SetItemCount(int count)
    {
        count = Math.Max(0, count);
        if (count == ItemCount)
        {
            return;
        }

        ItemCount = count;
        MainThread.BeginInvokeOnMainThread(() => Changed?.Invoke(this, EventArgs.Empty));
    }
}

/// <summary>Déconnexion : le compteur repart de zéro.</summary>
public sealed class CartStateCleanup(CartState cart) : ISignOutCleanup
{
    public Task CleanAsync()
    {
        cart.SetItemCount(0);
        return Task.CompletedTask;
    }
}
