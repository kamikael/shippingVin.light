using api.shippingVin.light.Auth;
using api.shippingVin.light.Errors;
using api.shippingVin.light.Storage;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using shared.shippingVin.light.Constants;
using shared.shippingVin.light.Contracts.Files;
using shared.shippingVin.light.Enums;
using shared.shippingVin.light.Storage;

namespace api.shippingVin.light.Controllers;

[ApiController]
[Authorize]
[Tags("Fichiers")]
public sealed class FilesController(IFileStorage storage, UploadProcessor processor) : ControllerBase
{
    // Limite de la requête au-dessus des 5 Mo autorisés : un fichier de 6 Mo arrive jusqu'au contrôle
    // de taille et reçoit un 400 explicite plutôt qu'un rejet brut du serveur.
    private const long MaxRequestBytes = 20 * 1024 * 1024;

    /// <summary>
    /// Envoie une photo (JPG, PNG, WebP) ou, pour les documents magasin/livreur, un PDF. 5 Mo max.
    /// Les images sont réduites à 1200 px de large. Les documents (StoreDocument, DriverDocument) sont privés.
    /// </summary>
    [HttpPost(ApiRoutes.Files.Base)]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [RequestSizeLimit(MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxRequestBytes)]
    [ProducesResponseType<FileUploadResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<FileUploadResponse>> Upload(
        IFormFile? file,
        [FromQuery] FileCategory category,
        CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(category))
        {
            throw new ValidationException([new ValidationFailure("category", "Catégorie de fichier inconnue.")]);
        }

        var policy = FileCategoryPolicy.For(category);
        if (policy.UploadRoles.Length > 0 && !policy.UploadRoles.Any(User.IsInRole))
        {
            throw ApiException.Forbidden("Votre compte ne peut pas envoyer ce type de fichier.", "upload_forbidden");
        }

        var processed = await processor.ProcessAsync(file, policy.AllowPdf, cancellationToken);
        await using var content = processed.Content;

        // Nom régénéré côté serveur : jamais celui envoyé par le client.
        var fileName = $"{Guid.CreateVersion7()}{processed.Format.Extension}";
        var url = ToAbsolute(await storage.SaveAsync(content, policy.Folder, fileName, cancellationToken));

        return Created(url, new FileUploadResponse(url));
    }

    /// <summary>Lit un document privé (CNI, licence…). Réservé aux administrateurs.</summary>
    [HttpGet(ApiRoutes.Files.Private)]
    [Authorize(Roles = AppRoles.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPrivate(string id, CancellationToken cancellationToken)
    {
        var stream = LocalFileStorage.SafeFileName().IsMatch(id)
            ? await storage.OpenReadAsync($"{FileFolders.Private}/{id}", cancellationToken)
            : null;

        if (stream is null)
        {
            throw ApiException.NotFound("Document introuvable.", "file_not_found");
        }

        // Document sensible : jamais mis en cache.
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(stream, FileFormats.ContentTypeForExtension(id));
    }

    /// <summary>Sans Storage:PublicBaseUrl configurée, complète l'URL avec l'adresse de la requête.</summary>
    private string ToAbsolute(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out _) ? url : $"{Request.Scheme}://{Request.Host}{url}";
}
