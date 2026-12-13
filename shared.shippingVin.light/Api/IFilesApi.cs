using Refit;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Files;
using shared.shippingVin.light.Enums;

namespace shared.shippingVin.light.Api;

/// <summary>Client Refit de l'envoi et de la lecture de fichiers.</summary>
public interface IFilesApi
{
    /// <summary>Envoie une image (JPEG, PNG, WebP) ou, pour les documents, un PDF. 5 Mo max.</summary>
    /// <param name="file">Ex. <c>new StreamPart(stream, "photo.jpg", "image/jpeg")</c>.</param>
    [Multipart]
    [Post("/" + ApiRoutes.Files.Base)]
    [Headers("Authorization: Bearer")]
    Task<FileUploadResponse> UploadAsync(
        [AliasAs("file")] StreamPart file,
        [Query] FileCategory category,
        CancellationToken cancellationToken = default);

    /// <summary>Lit un document privé (admin uniquement).</summary>
    /// <param name="id">Dernier segment de l'URL privée (ex. « 0193….pdf »).</param>
    [Get("/" + ApiRoutes.Files.Private)]
    [Headers("Authorization: Bearer")]
    Task<Stream> GetPrivateAsync(string id, CancellationToken cancellationToken = default);
}
