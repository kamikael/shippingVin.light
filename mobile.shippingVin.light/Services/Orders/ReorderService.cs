using mobile.shippingVin.light.Services.Cart;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Cart;
using shared.shippingVin.light.Contracts.Orders;
using shared.shippingVin.light.Contracts.Products;

namespace mobile.shippingVin.light.Services.Orders;

/// <summary>Résultat de « Commander à nouveau » : combien d'articles sont revenus dans le panier, lesquels manquent.</summary>
public sealed record ReorderResult(int Added, IReadOnlyList<string> Unavailable)
{
    public string Message => (Added, Unavailable.Count) switch
    {
        (0, _) => "Ces articles ne sont plus disponibles pour le moment.",
        (_, 0) => "Les articles ont été remis dans votre panier.",
        _ => $"Remis dans votre panier. Plus disponible : {string.Join(", ", Unavailable)}.",
    };
}

/// <summary>
/// « Commander à nouveau » (écrans 11b et « Mes commandes ») : remplit le panier avec les mêmes articles, s'ils sont
/// encore en vente et en stock (quantité limitée au stock, prix du jour). Le panier précédent est remplacé.
/// </summary>
public sealed class ReorderService(IStoresApi catalog, CartService cart)
{
    /// <summary>Le panier contient déjà des articles d'une autre commande : à confirmer avant de le remplacer.</summary>
    public bool WouldReplaceCart(OrderResponse order) => cart.ItemCount > 0;

    public async Task<ReorderResult> ReorderAsync(OrderResponse order, CancellationToken cancellationToken = default)
    {
        var available = new List<(ProductDetailResponse Product, int Quantity)>();
        var unavailable = new List<string>();
        foreach (var line in order.Lines)
        {
            ProductDetailResponse? product = null;
            try
            {
                product = await catalog.GetProductAsync(line.ProductId, cancellationToken);
            }
            catch (Exception ex) when (ApiErrors.Code(ex) is not null || ex is Refit.ApiException { StatusCode: System.Net.HttpStatusCode.NotFound })
            {
                // Produit retiré du catalogue.
            }

            if (product is { IsOrderable: true, Stock: > 0 })
            {
                available.Add((product, Math.Min(line.Quantity, product.Stock)));
            }
            else
            {
                unavailable.Add(line.ProductName);
            }
        }

        var added = 0;
        foreach (var (product, quantity) in available)
        {
            var item = new CartProduct(product.Id, product.StoreId, product.StoreName, product.Name, product.PhotoUrls.FirstOrDefault(),
                product.PromoPrice ?? product.Price, product.Stock, product.VolumeCl);
            var result = added == 0 ? cart.StartNewWith(item, quantity) : cart.Add(item, quantity);
            added += result.QuantityAdded;
        }

        return new ReorderResult(added, unavailable);
    }
}
