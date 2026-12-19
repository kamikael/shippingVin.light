using Microsoft.Extensions.Logging;
using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using shared.shippingVin.light.Api;

namespace mobile.shippingVin.light.Services;

/// <summary>
/// Affiche les erreurs d'appel API en message court (Toast), en français : pas de réseau, serveur injoignable,
/// validation… L'app ne plante jamais sur une erreur d'API.
/// </summary>
public interface IApiErrorPresenter
{
    /// <summary>Affiche l'erreur et renvoie son message, ou null si l'exception n'est pas une erreur d'API.</summary>
    Task<string?> ShowAsync(Exception exception);
}

public sealed class ApiErrorPresenter(ILogger<ApiErrorPresenter> logger) : IApiErrorPresenter
{
    public async Task<string?> ShowAsync(Exception exception)
    {
        if (ApiErrors.IsCancellation(exception))
        {
            return null;
        }

        var message = ApiErrors.Describe(exception);
        if (message is null)
        {
            return null;
        }

        if (ApiErrors.Unwrap(exception) is HttpRequestException and not NoConnectionException)
        {
            logger.LogWarning(exception, "Appel API en échec.");
        }

        await MainThread.InvokeOnMainThreadAsync(() => Toast.Make(message, ToastDuration.Long).Show());
        return message;
    }
}
