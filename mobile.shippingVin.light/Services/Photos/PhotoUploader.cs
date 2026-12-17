using System.Net;
using Microsoft.Extensions.Logging;
using Refit;
using shared.shippingVin.light.Api;
using shared.shippingVin.light.Enums;

namespace mobile.shippingVin.light.Services.Photos;

/// <summary>
/// Envoi d'une photo de produit avec reprise : si le réseau coupe, on attend son retour puis on renvoie ;
/// une erreur passagère du serveur est retentée quelques fois. Une erreur définitive (fichier refusé…) remonte.
/// </summary>
public interface IPhotoUploader
{
    /// <param name="waitingForNetwork">Appelé avec true quand l'envoi attend le réseau, false quand il reprend.</param>
    Task<string> UploadAsync(string filePath, Action<bool>? waitingForNetwork, CancellationToken cancellationToken);
}

public sealed class PhotoUploader(IFilesApi files, IConnectivityService connectivity, ILogger<PhotoUploader> logger) : IPhotoUploader
{
    private const int MaxServerRetries = 4;

    public async Task<string> UploadAsync(string filePath, Action<bool>? waitingForNetwork, CancellationToken cancellationToken)
    {
        var serverRetries = 0;
        while (true)
        {
            if (!connectivity.IsConnected)
            {
                waitingForNetwork?.Invoke(true);
                await WaitForNetworkAsync(cancellationToken);
                waitingForNetwork?.Invoke(false);
            }

            try
            {
                await using var stream = File.OpenRead(filePath);
                var part = new StreamPart(stream, Path.GetFileName(filePath), "image/jpeg");
                var response = await files.UploadAsync(part, FileCategory.Product, cancellationToken);
                return response.Url;
            }
            catch (Exception ex) when (IsNetworkLoss(ex, cancellationToken))
            {
                // Coupure pendant l'envoi : on attend le réseau (boucle) sans limite de tentatives.
                logger.LogInformation(ex, "Envoi de photo interrompu, reprise au retour du réseau.");
                if (connectivity.IsConnected)
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                }
            }
            catch (Exception ex) when (IsTransientServerError(ex) && serverRetries < MaxServerRetries)
            {
                serverRetries++;
                logger.LogWarning(ex, "Envoi de photo : erreur passagère, nouvel essai {Try}.", serverRetries);
                await Task.Delay(TimeSpan.FromSeconds(2 * serverRetries), cancellationToken);
            }
        }
    }

    private static bool IsNetworkLoss(Exception ex, CancellationToken cancellationToken) =>
        !cancellationToken.IsCancellationRequested
        && ex is NoConnectionException
            or HttpRequestException { StatusCode: null }
            or TaskCanceledException { InnerException: TimeoutException }
            or IOException;

    private static bool IsTransientServerError(Exception ex) =>
        ex is ApiException { StatusCode: >= HttpStatusCode.InternalServerError or HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests };

    private async Task WaitForNetworkAsync(CancellationToken cancellationToken)
    {
        var back = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, bool connected)
        {
            if (connected)
            {
                back.TrySetResult();
            }
        }

        connectivity.ConnectivityChanged += OnChanged;
        try
        {
            if (connectivity.IsConnected)
            {
                return;
            }

            await using (cancellationToken.Register(() => back.TrySetCanceled(cancellationToken)))
            {
                await back.Task;
            }
        }
        finally
        {
            connectivity.ConnectivityChanged -= OnChanged;
        }
    }
}
