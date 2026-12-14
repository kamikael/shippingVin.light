using System.Net;
using System.Text.Json;
using MudBlazor;
using Refit;

namespace admin.shippingVin.light.Services;

/// <summary>
/// Gestion uniforme des erreurs d'appel API : message en français dans un Snackbar, jamais d'écran d'erreur.
/// Usage : <c>var store = await Errors.RunAsync(() => Stores.ApproveAsync(id), "Magasin validé.");</c>
/// </summary>
public sealed class ApiErrorHandler(ISnackbar snackbar, ILogger<ApiErrorHandler> logger)
{
    public async Task<T?> RunAsync<T>(Func<Task<T>> call, string? successMessage = null)
    {
        try
        {
            var result = await call();
            ShowSuccess(successMessage);
            return result;
        }
        catch (Exception ex) when (Handle(ex))
        {
            return default;
        }
    }

    /// <returns>true si l'appel a réussi.</returns>
    public async Task<bool> RunAsync(Func<Task> call, string? successMessage = null)
    {
        try
        {
            await call();
            ShowSuccess(successMessage);
            return true;
        }
        catch (Exception ex) when (Handle(ex))
        {
            return false;
        }
    }

    /// <summary>Affiche l'erreur et renvoie true si elle est gérée (erreurs d'API, réseau, annulation).</summary>
    public bool Handle(Exception exception)
    {
        if (exception is OperationCanceledException and not TaskCanceledException { InnerException: TimeoutException })
        {
            return true; // navigation ou rechargement : rien à afficher
        }

        var message = Describe(exception);
        if (message is null)
        {
            return false;
        }

        snackbar.Add(message, Severity.Error);
        return true;
    }

    /// <summary>Message lisible pour l'admin, ou null si l'exception n'est pas une erreur d'appel API.</summary>
    public string? Describe(Exception exception)
    {
        switch (exception)
        {
            case ApiException api:
                return DescribeApiError(api);

            case HttpRequestException or TaskCanceledException:
                logger.LogWarning(exception, "API injoignable.");
                return "Impossible de joindre le serveur. Vérifiez la connexion et réessayez.";

            default:
                return null;
        }
    }

    private static string DescribeApiError(ApiException exception)
    {
        var (title, fieldErrors) = ReadProblem(exception.Content);

        return exception.StatusCode switch
        {
            HttpStatusCode.BadRequest when fieldErrors.Count > 0 => string.Join(" ", fieldErrors),
            HttpStatusCode.Unauthorized => title ?? "Votre session a expiré. Reconnectez-vous.",
            HttpStatusCode.Forbidden => "Action réservée aux administrateurs.",
            HttpStatusCode.TooManyRequests => "Trop de requêtes. Réessayez dans quelques instants.",
            >= HttpStatusCode.InternalServerError => "Une erreur est survenue sur le serveur. Réessayez plus tard.",
            _ => title ?? "La demande n'a pas pu aboutir.",
        };
    }

    /// <summary>Lit le ProblemDetails de l'API : « title » et messages de « errors ».</summary>
    private static (string? Title, List<string> FieldErrors) ReadProblem(string? content)
    {
        var fieldErrors = new List<string>();
        if (string.IsNullOrWhiteSpace(content))
        {
            return (null, fieldErrors);
        }

        try
        {
            using var document = JsonDocument.Parse(content);
            var root = document.RootElement;
            var title = root.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;

            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Object)
            {
                foreach (var field in errors.EnumerateObject())
                {
                    if (field.Value.ValueKind == JsonValueKind.Array)
                    {
                        fieldErrors.AddRange(field.Value.EnumerateArray()
                            .Where(m => m.ValueKind == JsonValueKind.String)
                            .Select(m => m.GetString()!));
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

    private void ShowSuccess(string? message)
    {
        if (message is not null)
        {
            snackbar.Add(message, Severity.Success);
        }
    }
}
