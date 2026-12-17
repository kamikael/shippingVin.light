using MudBlazor;
using shared.shippingVin.light.Api;

namespace admin.shippingVin.light.Services;

/// <summary>
/// Gestion uniforme des erreurs d'appel API : message en français (shared ApiErrors) dans un Snackbar, jamais d'écran d'erreur.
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
        if (ApiErrors.IsCancellation(exception))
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
        var message = ApiErrors.Describe(exception);
        if (message is not null && exception is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(exception, "API injoignable.");
        }

        return message is "Vous n'avez pas accès à cette action." ? "Action réservée aux administrateurs." : message;
    }

    public void ShowSuccess(string? message)
    {
        if (message is not null)
        {
            snackbar.Add(message, Severity.Success);
        }
    }

    /// <summary>Saisie refusée (valeur invalide) : message d'avertissement, le détail est sous chaque champ.</summary>
    public void ShowValidation(string message) => snackbar.Add(message, Severity.Warning);
}
