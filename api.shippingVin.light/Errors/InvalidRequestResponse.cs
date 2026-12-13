using Microsoft.AspNetCore.Mvc;

namespace api.shippingVin.light.Errors;

/// <summary>
/// Réponse 400 quand la requête n'a même pas pu être lue (JSON mal formé, valeur d'enum inconnue, mauvais type…).
/// Remplace les messages techniques en anglais du sérialiseur par un message clair, au format ValidationProblemDetails
/// comme les erreurs FluentValidation.
/// </summary>
public static class InvalidRequestResponse
{
    public static IActionResult Create(ActionContext context)
    {
        var errors = context.ModelState
            .Where(entry => entry.Value is { Errors.Count: > 0 })
            .ToList();

        // Une erreur de lecture JSON entraîne aussi « le champ request est obligatoire » : bruit inutile.
        var hasJsonErrors = errors.Any(e => e.Key.StartsWith('$'));

        var fields = errors
            .Where(e => !(hasJsonErrors && !e.Key.StartsWith('$')))
            .ToDictionary(
                e => FieldName(e.Key),
                e => e.Key.StartsWith('$')
                    ? ["Valeur invalide ou mal formée."]
                    : e.Value!.Errors.Select(err => string.IsNullOrEmpty(err.ErrorMessage) ? "Valeur invalide." : err.ErrorMessage).ToArray());

        return new BadRequestObjectResult(new ValidationProblemDetails(fields)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Certaines informations sont invalides."
        });
    }

    /// <summary>« $.group » → « group », « $.days[0].opens » → « days[0].opens », « $ » → « body ».</summary>
    private static string FieldName(string key) => key switch
    {
        "$" => "body",
        _ when key.StartsWith("$.") => key[2..],
        _ => key
    };
}
