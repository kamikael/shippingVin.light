using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using api.shippingVin.light.Data;
using api.shippingVin.light.Observability;

namespace api.shippingVin.light.Errors;

/// <summary>
/// Middleware d'erreurs (branché par UseExceptionHandler) : toute exception devient une réponse ProblemDetails (RFC 9457).
/// - ApiException → son code HTTP et son message ;
/// - ValidationException (FluentValidation) → 400 avec le détail par champ ;
/// - le reste → 500 générique, détail uniquement dans les logs.
/// Le client ne reçoit jamais de message d'exception ni de pile d'appels : seulement un titre et le « requestId »
/// (aussi dans l'en-tête X-Request-Id) qui permet de retrouver l'erreur complète dans le fichier de log.
/// </summary>
public sealed class GlobalExceptionHandler(IProblemDetailsService problemDetailsService, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // Le middleware de contexte est déjà sorti de la pile : on remet RequestId / UtilisateurId / CommandeId.
        using var _ = RequestLogContext.Push(httpContext);
        ProblemDetails problem;

        switch (exception)
        {
            case ApiException api:
                problem = new ProblemDetails { Status = api.StatusCode, Title = api.Message };
                if (api.Code is not null)
                {
                    problem.Extensions["code"] = api.Code;
                }
                break;

            case ValidationException validation:
                problem = new ValidationProblemDetails(
                    validation.Errors
                        .GroupBy(e => e.PropertyName)
                        .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()))
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Certaines informations sont invalides."
                };
                break;

            case DbUpdateConcurrencyException:
                // Deux actions simultanées sur la même commande : la seconde est refusée plutôt que d'écraser la première.
                logger.LogWarning(exception, "Modification concurrente refusée sur {Method:l} {Path:l}", httpContext.Request.Method, httpContext.Request.Path);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Cet élément vient d'être modifié par ailleurs. Rechargez puis réessayez."
                };
                problem.Extensions["code"] = "concurrent_update";
                break;

            case DbUpdateException db when db.IsUniqueViolation():
                logger.LogWarning(exception, "Doublon refusé par la base sur {Method:l} {Path:l}", httpContext.Request.Method, httpContext.Request.Path);
                // Doublon détecté par un index unique (ex. deux inscriptions simultanées avec le même numéro).
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Cette information est déjà utilisée par un autre compte."
                };
                problem.Extensions["code"] = "duplicate";
                break;

            case DbUpdateException db when db.IsForeignKeyViolation():
                logger.LogWarning(exception, "Suppression refusée (élément référencé) sur {Method:l} {Path:l}", httpContext.Request.Method, httpContext.Request.Path);
                // Suppression d'un élément encore référencé (catégorie avec produits, ville avec livreurs…).
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status409Conflict,
                    Title = "Cet élément est utilisé ailleurs : il ne peut pas être supprimé. Désactivez-le à la place."
                };
                problem.Extensions["code"] = "in_use";
                break;

            default:
                logger.LogError(exception, "Erreur non gérée sur {Method:l} {Path:l}", httpContext.Request.Method, httpContext.Request.Path);
                problem = new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Une erreur inattendue est survenue. Réessayez plus tard."
                };
                break;
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception
        });
    }
}
