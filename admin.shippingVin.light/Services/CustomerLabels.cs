using shared.shippingVin.light.Enums;

namespace admin.shippingVin.light.Services;

/// <summary>Libellés de la page A5 « Clients ».</summary>
public static class CustomerLabels
{
    /// <summary>Colonne « Signalement » (maquette : « Âge refusé à la livraison »).</summary>
    public static string Report(CustomerReportType type) => type switch
    {
        CustomerReportType.AgeRefusedAtDelivery => "Âge refusé à la livraison",
        CustomerReportType.CustomerAbsent => "Client absent",
        CustomerReportType.RepeatedCancellations => "Annulations répétées",
        _ => "Autre",
    };

    /// <summary>« Inscrit le 9 déc. ».</summary>
    public static string Since(DateTime utc) => $"Inscrit le {AdminFormats.ShortDate(utc)}";
}
