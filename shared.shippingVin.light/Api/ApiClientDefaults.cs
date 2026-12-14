using System.Text.Json;
using Refit;

namespace shared.shippingVin.light.Api;

/// <summary>
/// Réglages communs des clients Refit (admin, mobile) : JSON identique à celui de l'API
/// (camelCase, enums en texte « Pending », « Admin »…), via <see cref="ApiJsonContext"/>.
/// Création d'un client : <c>RestService.ForGenerated&lt;IAuthApi&gt;(httpClient, ApiClientDefaults.CreateRefitSettings())</c>.
/// </summary>
public static class ApiClientDefaults
{
    public static JsonSerializerOptions JsonOptions => ApiJsonContext.Default.Options;

    public static RefitSettings CreateRefitSettings() => RefitSettings.ForJsonContext(ApiJsonContext.Default);
}
