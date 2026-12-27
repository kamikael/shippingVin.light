using System.Text.Json.Serialization;

namespace shared.shippingVin.light.Enums;

/// <summary>Véhicule du livreur (« Devenir livreur »).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VehicleType>))]
public enum VehicleType
{
    Motorbike = 1,
    Bicycle = 2,
    Car = 3,
}

/// <summary>Validation du compte livreur par l'équipe BOIT EXPRESS.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DriverStatus>))]
public enum DriverStatus
{
    /// <summary>Inscrit, documents en cours de vérification : ne reçoit aucune mission.</summary>
    Pending = 1,

    /// <summary>Validé : reçoit les missions de sa ville quand il est disponible.</summary>
    Active = 2,

    /// <summary>Refusé (motif) : peut renvoyer ses documents.</summary>
    Rejected = 3,

    /// <summary>Suspendu par un administrateur : ne reçoit plus de missions.</summary>
    Suspended = 4,
}

/// <summary>Documents du livreur (privés : vus seulement par l'équipe BOIT EXPRESS).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DriverDocumentType>))]
public enum DriverDocumentType
{
    /// <summary>Carte nationale d'identité.</summary>
    IdCard = 1,

    /// <summary>Permis de conduire (moto, voiture).</summary>
    DrivingLicense = 2,

    /// <summary>Carte grise du véhicule (moto, voiture).</summary>
    VehicleRegistration = 3,
}

/// <summary>Puces de la page A3 « Livreurs ».</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AdminDriverFilter>))]
public enum AdminDriverFilter
{
    All = 1,
    Pending = 2,
    Available = 3,
    OnMission = 4,
    Suspended = 5,
}
