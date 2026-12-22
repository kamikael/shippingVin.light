using System.Text.Json;
using Microsoft.Extensions.Logging;
using mobile.shippingVin.light.Services.Auth;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Cart;

namespace mobile.shippingVin.light.Services.Cart;

/// <summary>
/// Panier du client (écrans 07 et 08) : règles dans <see cref="shared.shippingVin.light.Cart.Cart"/> (un magasin,
/// quantité ≤ stock, total), enregistré dans les Preferences du téléphone à chaque changement pour survivre à la
/// fermeture de l'app. Met à jour le compteur de l'onglet « Panier (n) » (<see cref="CartState"/>).
/// Vidé à la déconnexion : le panier appartient au compte connecté sur ce téléphone.
/// </summary>
public sealed class CartService(IPreferences preferences, CartState state, ILogger<CartService> logger) : ISignOutCleanup
{
    private const string PreferenceKey = "cart.v1";

    private readonly Lock _gate = new();
    private shared.shippingVin.light.Cart.Cart? _cart;

    public event EventHandler? Changed;

    public Guid? StoreId => Read(c => c.StoreId);

    public string? StoreName => Read(c => c.StoreName);

    public IReadOnlyList<CartLine> Lines => Read(c => c.Lines.ToList());

    public int ItemCount => Read(c => c.ItemCount);

    public decimal Total => Read(c => c.Total);

    public int QuantityOf(Guid productId) => Read(c => c.QuantityOf(productId));

    /// <summary>À appeler au démarrage : relit le panier enregistré et affiche le compteur de l'onglet.</summary>
    public void Load() => Read(c => c.ItemCount);

    public CartAddResult Add(CartProduct product, int quantity) => Write(c => c.Add(product, quantity));

    /// <summary>« Vider le panier et ajouter » (produit d'un autre magasin).</summary>
    public CartAddResult StartNewWith(CartProduct product, int quantity) => Write(c => c.StartNewWith(product, quantity));

    public int SetQuantity(Guid productId, int quantity) => Write(c => c.SetQuantity(productId, quantity));

    public void Remove(Guid productId) => Write(c =>
    {
        c.Remove(productId);
        return 0;
    });

    public void Clear() => Write(c =>
    {
        c.Clear();
        return 0;
    });

    public Task CleanAsync()
    {
        Clear();
        return Task.CompletedTask;
    }

    private T Read<T>(Func<shared.shippingVin.light.Cart.Cart, T> read)
    {
        lock (_gate)
        {
            return read(EnsureLoaded());
        }
    }

    private T Write<T>(Func<shared.shippingVin.light.Cart.Cart, T> change)
    {
        T result;
        int count;
        lock (_gate)
        {
            var cart = EnsureLoaded();
            result = change(cart);
            Save(cart);
            count = cart.ItemCount;
        }

        state.SetItemCount(count);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    private shared.shippingVin.light.Cart.Cart EnsureLoaded()
    {
        if (_cart is not null)
        {
            return _cart;
        }

        _cart = shared.shippingVin.light.Cart.Cart.FromSnapshot(ReadSnapshot());
        state.SetItemCount(_cart.ItemCount);
        return _cart;
    }

    private CartSnapshot? ReadSnapshot()
    {
        var json = preferences.Get<string?>(PreferenceKey, null);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize(json, ApiJsonContext.Default.CartSnapshot);
        }
        catch (JsonException ex)
        {
            // Panier illisible (ancienne version, données abîmées) : on repart d'un panier vide plutôt que de planter.
            logger.LogWarning(ex, "Panier enregistré illisible : remis à zéro.");
            preferences.Remove(PreferenceKey);
            return null;
        }
    }

    private void Save(shared.shippingVin.light.Cart.Cart cart)
    {
        if (cart.IsEmpty)
        {
            preferences.Remove(PreferenceKey);
            return;
        }

        preferences.Set(PreferenceKey, JsonSerializer.Serialize(cart.ToSnapshot(), ApiJsonContext.Default.CartSnapshot));
    }
}
