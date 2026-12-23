using api.shippingVin.light.Auth;
using Serilog;
using Serilog.Context;

namespace api.shippingVin.light.Observability;

/// <summary>
/// Propriétés de corrélation ajoutées à chaque log d'une requête : RequestId, UtilisateurId, CommandeId.
/// Les noms sont stables : ce sont eux qu'on filtre dans les logs pour retrouver un plantage.
/// </summary>
public static class RequestLogContext
{
    public const string RequestId = "RequestId";
    public const string UtilisateurId = "UtilisateurId";
    public const string CommandeId = "CommandeId";

    /// <summary>En-tête renvoyé au client : la valeur à donner au support pour retrouver la requête dans les logs.</summary>
    public const string RequestIdHeader = "X-Request-Id";

    /// <summary>Noms de paramètre de route qui désignent une commande (ex. api/v1/orders/{orderId}).</summary>
    private static readonly string[] OrderRouteKeys = ["reference", "orderId", "commandeId"];

    /// <summary>
    /// Ajoute les propriétés connues au contexte de log jusqu'au Dispose.
    /// Appelé par le middleware (après l'authentification) et par le gestionnaire d'erreurs, qui s'exécute
    /// une fois le middleware déjà sorti de la pile.
    /// </summary>
    public static IDisposable Push(HttpContext context)
    {
        var pushed = new List<IDisposable> { LogContext.PushProperty(RequestId, context.TraceIdentifier) };

        if (context.User.GetUserIdOrNull() is { } userId)
        {
            pushed.Add(LogContext.PushProperty(UtilisateurId, userId));
        }

        if (OrderIdOf(context) is { } orderId)
        {
            pushed.Add(LogContext.PushProperty(CommandeId, orderId));
        }

        return new CompositeDisposable(pushed);
    }

    /// <summary>
    /// Ajoute les propriétés à la ligne de synthèse de UseSerilogRequestLogging (une ligne par requête).
    /// Pour un CommandeId connu seulement dans le code (création de commande), appeler <see cref="SetOrder"/>.
    /// </summary>
    public static void EnrichSummary(IDiagnosticContext diagnostic, HttpContext context)
    {
        diagnostic.Set(RequestId, context.TraceIdentifier);

        if (context.User.GetUserIdOrNull() is { } userId)
        {
            diagnostic.Set(UtilisateurId, userId);
        }

        if (OrderIdOf(context) is { } orderId)
        {
            diagnostic.Set(CommandeId, orderId);
        }
    }

    /// <summary>
    /// Commande connue en cours de traitement (ex. juste créée) : l'ajoute aux logs suivants et à la ligne de synthèse.
    /// Usage : <c>using var _ = RequestLogContext.SetOrder(diagnostic, order.Reference);</c>
    /// </summary>
    public static IDisposable SetOrder(IDiagnosticContext diagnostic, string reference)
    {
        diagnostic.Set(CommandeId, reference);
        return LogContext.PushProperty(CommandeId, reference);
    }

    private static string? OrderIdOf(HttpContext context)
    {
        foreach (var key in OrderRouteKeys)
        {
            if (context.Request.RouteValues.TryGetValue(key, out var value) && value?.ToString() is { Length: > 0 } id)
            {
                return id;
            }
        }
        return null;
    }

    private sealed class CompositeDisposable(List<IDisposable> items) : IDisposable
    {
        public void Dispose()
        {
            // Ordre inverse : LogContext est une pile.
            for (var i = items.Count - 1; i >= 0; i--)
            {
                items[i].Dispose();
            }
        }
    }
}

/// <summary>Middleware placé après UseAuthentication : l'utilisateur et la route sont connus.</summary>
public sealed class RequestLogContextMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context)
    {
        using (RequestLogContext.Push(context))
        {
            await next(context);
        }
    }
}
