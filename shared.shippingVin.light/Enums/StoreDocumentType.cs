using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Pièce justificative d'un magasin, examinée par l'admin avant validation.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<StoreDocumentType>))]
public enum StoreDocumentType
{
    /// <summary>Registre du commerce (RCCM).</summary>
    TradeRegister = 1,

    /// <summary>Licence de vente d'alcool.</summary>
    AlcoholLicense = 2
}
