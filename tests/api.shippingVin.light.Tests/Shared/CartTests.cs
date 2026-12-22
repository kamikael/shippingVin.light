using System.Text.Json;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Cart;

namespace api.shippingVin.light.Tests.Shared;

/// <summary>Panier du client (écran 07 → 08) : un magasin, quantité ≤ stock, total, sauvegarde sur le téléphone.</summary>
public sealed class CartTests
{
    private static readonly Guid Plateau = Guid.NewGuid();
    private static readonly Guid Akwa = Guid.NewGuid();

    private static CartProduct Wine(int stock = 12, decimal price = 18_500, Guid? store = null, Guid? id = null) =>
        new(id ?? WineId, store ?? Plateau, "Cave du Plateau", "Domaine des Collines 2019", "/files/p.jpg", price, stock, 75);

    private static readonly Guid WineId = Guid.NewGuid();

    [Fact]
    public void Adding_a_product_twice_adds_up_quantities_and_total()
    {
        var cart = new Cart();

        cart.Add(Wine(), 2);
        var result = cart.Add(Wine(), 1);

        Assert.Equal(CartAddStatus.Added, result.Status);
        Assert.Single(cart.Lines);
        Assert.Equal(3, cart.ItemCount);
        Assert.Equal(55_500, cart.Total);
        Assert.Equal(Plateau, cart.StoreId);
    }

    [Fact]
    public void Quantity_never_exceeds_the_stock()
    {
        var cart = new Cart();
        cart.Add(Wine(stock: 5), 4);

        var limited = cart.Add(Wine(stock: 5), 3);
        var none = cart.Add(Wine(stock: 5), 1);

        Assert.Equal((CartAddStatus.LimitedByStock, 1, 5), (limited.Status, limited.QuantityAdded, limited.QuantityInCart));
        Assert.Equal(CartAddStatus.NoStockLeft, none.Status);
        Assert.Equal(5, cart.QuantityOf(WineId));
        Assert.Equal(0, cart.RemainingFor(WineId, 5));
    }

    [Fact]
    public void Out_of_stock_product_is_not_added()
    {
        var cart = new Cart();

        Assert.Equal(CartAddStatus.NoStockLeft, cart.Add(Wine(stock: 0), 1).Status);
        Assert.True(cart.IsEmpty);
        Assert.Null(cart.StoreId);
    }

    [Fact]
    public void Lower_stock_on_the_product_page_brings_the_line_back_down()
    {
        var cart = new Cart();
        cart.Add(Wine(stock: 10), 8);

        var result = cart.Add(Wine(stock: 3), 1);

        Assert.Equal(CartAddStatus.NoStockLeft, result.Status);
        Assert.Equal(3, cart.QuantityOf(WineId));
    }

    [Fact]
    public void A_product_from_another_store_is_refused_until_the_cart_is_restarted()
    {
        var cart = new Cart();
        cart.Add(Wine(), 2);
        var beer = new CartProduct(Guid.NewGuid(), Akwa, "Le Comptoir d'Akwa", "Castel 65 cl", null, 650, 100, 65);

        var refused = cart.Add(beer, 1);
        var restarted = cart.StartNewWith(beer, 6);

        Assert.Equal(CartAddStatus.OtherStore, refused.Status);
        Assert.Equal(CartAddStatus.Added, restarted.Status);
        Assert.Equal(Akwa, cart.StoreId);
        Assert.Equal("Le Comptoir d'Akwa", cart.StoreName);
        Assert.Equal(3_900, cart.Total);
        Assert.Single(cart.Lines);
    }

    [Fact]
    public void Setting_quantity_is_clamped_and_zero_removes_the_line()
    {
        var cart = new Cart();
        cart.Add(Wine(stock: 4), 1);

        Assert.Equal(4, cart.SetQuantity(WineId, 9));
        Assert.Equal(0, cart.SetQuantity(WineId, 0));
        Assert.True(cart.IsEmpty);
        Assert.Null(cart.StoreId);
    }

    [Fact]
    public void Emptied_cart_accepts_another_store()
    {
        var cart = new Cart();
        cart.Add(Wine(), 1);
        cart.Remove(WineId);

        var result = cart.Add(Wine(store: Akwa, id: Guid.NewGuid()), 1);

        Assert.Equal(CartAddStatus.Added, result.Status);
        Assert.Equal(Akwa, cart.StoreId);
    }

    [Fact]
    public void Cart_survives_a_round_trip_through_json()
    {
        var cart = new Cart();
        cart.Add(Wine(), 2);
        cart.Add(new CartProduct(Guid.NewGuid(), Plateau, "Cave du Plateau", "Moët", null, 38_000, 8), 1);

        var json = JsonSerializer.Serialize(cart.ToSnapshot(), ApiJsonContext.Default.CartSnapshot);
        var restored = Cart.FromSnapshot(JsonSerializer.Deserialize(json, ApiJsonContext.Default.CartSnapshot));

        Assert.Equal(cart.Lines, restored.Lines);
        Assert.Equal(Plateau, restored.StoreId);
        Assert.Equal("Cave du Plateau", restored.StoreName);
        Assert.Equal(75_000, restored.Total);
    }

    [Fact]
    public void Damaged_or_unknown_saved_cart_gives_an_empty_cart()
    {
        Assert.True(Cart.FromSnapshot(null).IsEmpty);
        Assert.True(Cart.FromSnapshot(new CartSnapshot(99, Plateau, "X", [])).IsEmpty);

        var line = new CartLine(WineId, "Vin", null, 1000, 3, 2, 75);
        var restored = Cart.FromSnapshot(new CartSnapshot(Cart.SnapshotVersion, Plateau, "Cave",
            [line, line with { Quantity = 1 }, new CartLine(Guid.NewGuid(), "Vide", null, 500, 0, 5, null)]));

        Assert.Single(restored.Lines);
        Assert.Equal(2, restored.QuantityOf(WineId));
    }
}
