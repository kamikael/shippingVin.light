namespace shared.shippingVin.light.Contracts.Orders;

/// <summary>Limites d'une commande, communes à l'API (validation, colonnes) et aux apps (saisie).</summary>
public static class OrderLimits
{
    /// <summary>Produits différents par commande.</summary>
    public const int MaxLines = 50;

    public const int MaxQuantityPerLine = 99;

    /// <summary>Motif enregistré (refus du magasin, annulation).</summary>
    public const int ReasonMaxLength = 300;

    /// <summary>Précision du magasin quand il refuse pour « Autre ».</summary>
    public const int RejectDetailsMaxLength = 200;
}
