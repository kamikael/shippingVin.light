namespace shared.shippingVin.light.Cart;

/// <summary>Produit ajouté depuis la fiche produit (écran 07) : ce qu'il faut pour afficher et recalculer le panier.</summary>
/// <param name="UnitPrice">Prix payé : le prix promo s'il y en a un, sinon le prix.</param>
/// <param name="Stock">Stock connu au moment de l'ajout : la quantité ne le dépasse jamais.</param>
public sealed record CartProduct(
    Guid ProductId,
    Guid StoreId,
    string StoreName,
    string Name,
    string? PhotoUrl,
    decimal UnitPrice,
    int Stock,
    int? VolumeCl = null);

/// <summary>Ligne du panier (enregistrée telle quelle sur le téléphone).</summary>
public sealed record CartLine(
    Guid ProductId,
    string Name,
    string? PhotoUrl,
    decimal UnitPrice,
    int Quantity,
    int Stock,
    int? VolumeCl)
{
    public decimal LineTotal => UnitPrice * Quantity;
}

/// <summary>Panier enregistré sur le téléphone (JSON). <see cref="Version"/> : format, pour une future migration.</summary>
public sealed record CartSnapshot(int Version, Guid? StoreId, string? StoreName, IReadOnlyList<CartLine> Lines);

public enum CartAddStatus
{
    /// <summary>Toute la quantité demandée a été ajoutée.</summary>
    Added,

    /// <summary>Ajouté, mais limité au stock : <see cref="CartAddResult.QuantityAdded"/> &lt; quantité demandée.</summary>
    LimitedByStock,

    /// <summary>Rien ajouté : le panier contient déjà tout le stock disponible (ou le produit est épuisé).</summary>
    NoStockLeft,

    /// <summary>Rien ajouté : le panier contient les produits d'un autre magasin (une commande = un magasin).</summary>
    OtherStore,
}

public sealed record CartAddResult(CartAddStatus Status, int QuantityAdded, int QuantityInCart);

/// <summary>
/// Panier du client : un seul magasin à la fois (une commande = un magasin), quantité de chaque ligne entre 1 et le
/// stock connu, total en FCFA. Logique pure (sans MAUI), enregistrée par l'app via <see cref="ToSnapshot"/>.
/// </summary>
public sealed class Cart
{
    public const int SnapshotVersion = 1;

    private readonly List<CartLine> _lines = [];

    public Guid? StoreId { get; private set; }

    public string? StoreName { get; private set; }

    public IReadOnlyList<CartLine> Lines => _lines;

    public bool IsEmpty => _lines.Count == 0;

    /// <summary>Nombre d'articles (somme des quantités) : « Panier (3) ».</summary>
    public int ItemCount => _lines.Sum(l => l.Quantity);

    /// <summary>Total des articles en FCFA (hors frais de livraison).</summary>
    public decimal Total => _lines.Sum(l => l.LineTotal);

    public int QuantityOf(Guid productId) => _lines.FirstOrDefault(l => l.ProductId == productId)?.Quantity ?? 0;

    /// <summary>Combien on peut encore ajouter de ce produit sans dépasser son stock.</summary>
    public int RemainingFor(Guid productId, int stock) => Math.Max(0, stock - QuantityOf(productId));

    /// <summary>
    /// Ajoute <paramref name="quantity"/> unités, plafonnées au stock. Refuse un produit d'un autre magasin
    /// (<see cref="CartAddStatus.OtherStore"/>) : l'app propose alors de vider le panier (<see cref="StartNewWith"/>).
    /// Le prix et le stock de la ligne sont mis à jour avec ceux de la fiche affichée.
    /// </summary>
    public CartAddResult Add(CartProduct product, int quantity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);

        if (StoreId is { } current && current != product.StoreId && !IsEmpty)
        {
            return new CartAddResult(CartAddStatus.OtherStore, 0, 0);
        }

        var index = _lines.FindIndex(l => l.ProductId == product.ProductId);
        var inCart = index >= 0 ? _lines[index].Quantity : 0;
        var stock = Math.Max(0, product.Stock);
        var added = Math.Min(quantity, Math.Max(0, stock - inCart));

        if (added == 0)
        {
            // Le stock a pu baisser depuis l'ajout : on ramène la ligne au stock connu.
            if (index >= 0)
            {
                Replace(index, _lines[index] with { Stock = stock, UnitPrice = product.UnitPrice, Quantity = Math.Min(inCart, stock) });
            }

            return new CartAddResult(CartAddStatus.NoStockLeft, 0, QuantityOf(product.ProductId));
        }

        (StoreId, StoreName) = (product.StoreId, product.StoreName);
        var line = new CartLine(product.ProductId, product.Name, product.PhotoUrl, product.UnitPrice, inCart + added, stock, product.VolumeCl);
        if (index >= 0)
        {
            _lines[index] = line;
        }
        else
        {
            _lines.Add(line);
        }

        return new CartAddResult(added < quantity ? CartAddStatus.LimitedByStock : CartAddStatus.Added, added, line.Quantity);
    }

    /// <summary>« Vider le panier et ajouter » : nouveau panier avec ce seul produit.</summary>
    public CartAddResult StartNewWith(CartProduct product, int quantity)
    {
        Clear();
        return Add(product, quantity);
    }

    /// <summary>Quantité d'une ligne (boutons +/- du panier), entre 1 et le stock ; 0 ou moins retire la ligne.</summary>
    /// <returns>La quantité retenue (0 si la ligne est retirée ou absente).</returns>
    public int SetQuantity(Guid productId, int quantity)
    {
        var index = _lines.FindIndex(l => l.ProductId == productId);
        if (index < 0)
        {
            return 0;
        }

        if (quantity <= 0 || _lines[index].Stock <= 0)
        {
            Remove(productId);
            return 0;
        }

        var kept = Math.Min(quantity, _lines[index].Stock);
        _lines[index] = _lines[index] with { Quantity = kept };
        return kept;
    }

    public void Remove(Guid productId)
    {
        _lines.RemoveAll(l => l.ProductId == productId);
        if (IsEmpty)
        {
            (StoreId, StoreName) = (null, null);
        }
    }

    public void Clear()
    {
        _lines.Clear();
        (StoreId, StoreName) = (null, null);
    }

    public CartSnapshot ToSnapshot() => new(SnapshotVersion, StoreId, StoreName, _lines.ToList());

    /// <summary>
    /// Panier relu sur le téléphone. Données abîmées ou d'un autre format : panier vide. Les lignes invalides
    /// (quantité ≤ 0, doublons) sont écartées et les quantités ramenées au stock.
    /// </summary>
    public static Cart FromSnapshot(CartSnapshot? snapshot)
    {
        var cart = new Cart();
        if (snapshot is not { Version: SnapshotVersion, StoreId: { } storeId } || snapshot.Lines is null)
        {
            return cart;
        }

        foreach (var line in snapshot.Lines)
        {
            if (line is null || line.Quantity <= 0 || line.Stock <= 0 || line.UnitPrice < 0
                || cart._lines.Any(l => l.ProductId == line.ProductId))
            {
                continue;
            }

            cart._lines.Add(line with { Quantity = Math.Min(line.Quantity, line.Stock) });
        }

        if (!cart.IsEmpty)
        {
            (cart.StoreId, cart.StoreName) = (storeId, snapshot.StoreName);
        }

        return cart;
    }

    private void Replace(int index, CartLine line)
    {
        if (line.Quantity <= 0)
        {
            _lines.RemoveAt(index);
            if (IsEmpty)
            {
                (StoreId, StoreName) = (null, null);
            }
        }
        else
        {
            _lines[index] = line;
        }
    }
}
