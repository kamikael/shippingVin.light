using System.Net;
using System.Text.Json;
using System.IO;
using Refit;

namespace shared.shippingVin.light.Api;

/// <summary>Appel impossible car l'appareil n'a pas de réseau (levée avant d'envoyer la requête).</summary>
public sealed class NoConnectionException() : HttpRequestException("Pas de connexion internet.");

/// <summary>
/// Message lisible (français) pour une erreur d'appel à l'API, commun à l'admin et à l'app mobile.
/// Lit le ProblemDetails renvoyé par l'API (« title », « errors »).
/// </summary>
public static class ApiErrors
{
    public const string NoConnection = "Pas de connexion internet. Vérifiez votre réseau et réessayez.";
    public const string Unreachable = "Impossible de joindre le serveur. Réessayez dans un instant.";
    public const string Timeout = "Le serveur met trop de temps à répondre. Réessayez.";

    /// <summary>
    /// Refit (v18+) emballe dans <see cref="ApiRequestException"/> tout ce qui échoue avant la réponse
    /// (réseau, annulation, délai dépassé, NoConnectionException levée par un handler). Renvoie l'erreur d'origine.
    /// </summary>
    public static Exception Unwrap(Exception exception) =>
        exception is ApiRequestException { InnerException: { } inner } ? Unwrap(inner) : exception;

    /// <summary>
    /// Appel qui n'a pas atteint le serveur (pas de réseau, serveur injoignable, délai dépassé, connexion coupée).
    /// Sur Android, la panne d'origine peut être une exception Java (« Socket closed ») inconnue ici : toute
    /// <see cref="ApiRequestException"/> qui n'est pas une annulation volontaire compte comme une erreur réseau.
    /// </summary>
    public static bool IsNetworkError(Exception exception) =>
        Unwrap(exception) is HttpRequestException { StatusCode: null } or TaskCanceledException { InnerException: TimeoutException } or IOException
        || (exception is ApiRequestException && !IsCancellation(exception));

    /// <summary>Message pour l'utilisateur, ou null si l'exception n'est pas une erreur d'appel API.</summary>
    public static string? Describe(Exception exception) => Unwrap(exception) switch
    {
        NoConnectionException => NoConnection,
        ApiException api => DescribeApiError(api),
        TaskCanceledException { InnerException: TimeoutException } => Timeout,
        HttpRequestException => Unreachable,
        OperationCanceledException => null, // annulation volontaire : rien à afficher (voir IsCancellation)
        _ when exception is ApiRequestException => Unreachable, // panne réseau propre à la plateforme (ex. Java « Socket closed »)
        _ => null,
    };

    /// <summary>Annulation volontaire (page quittée, rechargement) : rien à afficher.</summary>
    public static bool IsCancellation(Exception exception) =>
        Unwrap(exception) is OperationCanceledException and not TaskCanceledException { InnerException: TimeoutException };

    /// <summary>
    /// Erreurs de validation (400) par champ, pour les afficher sous chaque champ d'un formulaire.
    /// Clé = nom de la propriété de la requête (ex. « Price »), insensible à la casse ; 1er message du champ.
    /// Vide si l'exception n'est pas une erreur de validation.
    /// </summary>
    public static IReadOnlyDictionary<string, string> FieldErrors(Exception exception)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (exception is ApiException { StatusCode: HttpStatusCode.BadRequest } api)
        {
            foreach (var (field, messages) in ReadProblem(api.Content).FieldErrors)
            {
                errors.TryAdd(field, messages[0]);
            }
        }

        return errors;
    }

    /// <summary>Code d'erreur métier de l'API (extension « code » du ProblemDetails, ex. « phone_taken »), ou null.</summary>
    public static string? Code(Exception exception)
    {
        if (exception is not ApiException { Content: { Length: > 0 } content })
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            return document.RootElement.ValueKind == JsonValueKind.Object
                && document.RootElement.TryGetProperty("code", out var code)
                && code.ValueKind == JsonValueKind.String
                    ? code.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Message (« title ») renvoyé par l'API pour une erreur métier, ou null.</summary>
    public static string? Title(Exception exception) =>
        exception is ApiException api ? ReadProblem(api.Content).Title : null;

    private static string DescribeApiError(ApiException exception)
    {
        var (title, fieldErrors) = ReadProblem(exception.Content);

        return exception.StatusCode switch
        {
            HttpStatusCode.BadRequest when fieldErrors.Count > 0 => string.Join(" ", fieldErrors.SelectMany(f => f.Messages)),
            HttpStatusCode.Unauthorized => title ?? "Votre session a expiré. Reconnectez-vous.",
            HttpStatusCode.Forbidden => "Vous n'avez pas accès à cette action.",
            HttpStatusCode.TooManyRequests => "Trop de requêtes. Réessayez dans quelques instants.",
            >= HttpStatusCode.InternalServerError => "Une erreur est survenue sur le serveur. Réessayez plus tard.",
            _ => title ?? "La demande n'a pas pu aboutir.",
        };
    }

    private static (string? Title, List<(string Field, List<string> Messages)> FieldErrors) ReadProblem(string? content)
    {
        var fieldErrors = new List<(string Field, List<string> Messages)>();
        if (string.IsNullOrWhiteSpace(content))
        {
            return (null, fieldErrors);
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return (null, fieldErrors);
            }

            var title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in errors.EnumerateObject().Where(f => f.Value.ValueKind == JsonValueKind.Array))
                {
                    var messages = field.Value.EnumerateArray()
                        .Where(m => m.ValueKind == JsonValueKind.String)
                        .Select(m => m.GetString()!)
                        .ToList();
                    if (messages.Count > 0)
                    {
                        fieldErrors.Add((field.Name, messages));
                    }
                }
            }

            return (title, fieldErrors);
        }
        catch (JsonException)
        {
            return (null, fieldErrors);
        }
    }
}
