using admin.shippingVin.light.Theme;
using shared.shippingVin.light.Enums;

namespace admin.shippingVin.light.Components.Shared;

/// <summary>Familles de badges de la maquette (couleur de fond / couleur du texte).</summary>
public enum BadgeTone
{
    /// <summary>À valider, à accepter : noir sur or.</summary>
    Warning,
    /// <summary>Actif, vérifié, payé : blanc sur vert olive.</summary>
    Success,
    /// <summary>Suspendu, refusé : blanc sur rouge.</summary>
    Danger,
    /// <summary>En cours (préparation, livraison) : blanc sur vin.</summary>
    Progress,
    /// <summary>En attente neutre (paiement, recherche livreur, hors ligne) : noir sur gris.</summary>
    Neutral,
    /// <summary>Information discrète (type de compte, moyen de paiement) : noir sur crème, bordé.</summary>
    Outline,
}

public static class BadgeTones
{
    /// <summary>Couleurs de chaque famille (contrastes AA vérifiés par test unitaire).</summary>
    public static readonly IReadOnlyDictionary<BadgeTone, (string Background, string Text)> Colors =
        new Dictionary<BadgeTone, (string, string)>
        {
            [BadgeTone.Warning] = (BrandColors.Gold, BrandColors.Ink),
            [BadgeTone.Success] = (BrandColors.Success, BrandColors.White),
            [BadgeTone.Danger] = (BrandColors.Danger, BrandColors.White),
            [BadgeTone.Progress] = (BrandColors.Wine, BrandColors.White),
            [BadgeTone.Neutral] = (BrandColors.Silver, BrandColors.Ink),
            [BadgeTone.Outline] = (BrandColors.Cream, BrandColors.Ink),
        };

    /// <summary>Libellé et couleur du statut d'un magasin (écran A2).</summary>
    public static (string Label, BadgeTone Tone) For(StoreStatus status) => status switch
    {
        StoreStatus.Pending => ("À valider", BadgeTone.Warning),
        StoreStatus.Active => ("Actif", BadgeTone.Success),
        StoreStatus.Rejected => ("Refusé", BadgeTone.Danger),
        StoreStatus.Suspended => ("Suspendu", BadgeTone.Danger),
        _ => (status.ToString(), BadgeTone.Neutral),
    };

    /// <summary>Libellé et couleur du statut d'une ville (écran A6).</summary>
    public static (string Label, BadgeTone Tone) For(CityStatus status) => status switch
    {
        CityStatus.Active => ("Active", BadgeTone.Success),
        CityStatus.ComingSoon => ("Bientôt", BadgeTone.Outline),
        CityStatus.Inactive => ("Inactive", BadgeTone.Neutral),
        _ => (status.ToString(), BadgeTone.Neutral),
    };
}
