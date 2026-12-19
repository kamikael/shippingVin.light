using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;
using Serilog.Formatting.Display;

namespace api.shippingVin.light.Observability;

/// <summary>Emplacement et rétention du fichier de log journalier (section « LogFile »).</summary>
public sealed class LogFileOptions
{
    public const string SectionName = "LogFile";

    /// <summary>Chemin relatif au dossier de l'API (ou absolu). La date est insérée avant l'extension : api-20261219.json.</summary>
    public string Path { get; set; } = "logs/api-.json";

    /// <summary>Nombre de fichiers journaliers conservés (14 jours).</summary>
    public int RetainedDays { get; set; } = 14;

    /// <summary>Console en JSON (production, collecte par l'hébergeur) ou en texte lisible (développement).</summary>
    public bool JsonConsole { get; set; } = true;
}

public static class LoggingSetup
{
    private const string ConsoleTextTemplate =
        "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}";

    /// <summary>
    /// Logger minimal utilisé avant la lecture de la configuration : capte un plantage au démarrage
    /// (configuration invalide, base injoignable…). Remplacé par <see cref="AddAppLogging"/> une fois l'hôte construit.
    /// </summary>
    public static void CreateBootstrapLogger() =>
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
            .Enrich.FromLogContext()
            .WriteTo.Console(new RenderedCompactJsonFormatter())
            .CreateBootstrapLogger();

    /// <summary>
    /// Serilog : console + fichier journalier JSON, niveaux lus dans « Serilog:MinimumLevel »,
    /// propriétés de contexte (RequestId, UtilisateurId, CommandeId) et masquage des données sensibles.
    /// </summary>
    public static WebApplicationBuilder AddAppLogging(this WebApplicationBuilder builder)
    {
        var file = builder.Configuration.GetSection(LogFileOptions.SectionName).Get<LogFileOptions>() ?? new LogFileOptions();
        var filePath = System.IO.Path.IsPathRooted(file.Path)
            ? file.Path
            : System.IO.Path.Combine(builder.Environment.ContentRootPath, file.Path);

        builder.Services.AddSerilog((services, logger) =>
        {
            logger
                .ReadFrom.Configuration(builder.Configuration)
                .ReadFrom.Services(services)
                .Enrich.FromLogContext()
                .Enrich.WithProperty("Application", "boitexpress-api")
                .Enrich.WithProperty("Environment", builder.Environment.EnvironmentName)
                .Enrich.With<SensitiveDataMasker>() // en dernier : voit toutes les propriétés
                .WriteTo.File(
                    new RenderedCompactJsonFormatter(),
                    filePath,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: Math.Max(1, file.RetainedDays),
                    shared: true);

            if (file.JsonConsole)
            {
                logger.WriteTo.Console(new RenderedCompactJsonFormatter());
            }
            else
            {
                logger.WriteTo.Console(new MessageTemplateTextFormatter(ConsoleTextTemplate));
            }
        });

        return builder;
    }

    /// <summary>
    /// Une ligne de synthèse par requête (méthode, chemin, code, durée) avec RequestId, UtilisateurId et CommandeId.
    /// À placer en tête du pipeline pour voir le code final, y compris celui écrit par le gestionnaire d'erreurs.
    /// Le RequestId est aussi renvoyé au client dans l'en-tête X-Request-Id.
    /// </summary>
    public static WebApplication UseAppRequestLogging(this WebApplication app)
    {
        app.Use((context, next) =>
        {
            // Au dernier moment : le gestionnaire d'erreurs vide les en-têtes avant d'écrire sa réponse.
            context.Response.OnStarting(() =>
            {
                context.Response.Headers[RequestLogContext.RequestIdHeader] = context.TraceIdentifier;
                return Task.CompletedTask;
            });
            return next(context);
        });

        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod:l} {RequestPath:l} → {StatusCode} en {Elapsed:0} ms";
            options.GetLevel = (context, _, exception) => exception is not null || context.Response.StatusCode >= 500
                ? LogEventLevel.Error
                : LogEventLevel.Information;
            options.EnrichDiagnosticContext = RequestLogContext.EnrichSummary;
        });

        return app;
    }

    /// <summary>Après UseAuthentication : ajoute UtilisateurId (et CommandeId si la route en contient un) aux logs.</summary>
    public static WebApplication UseRequestLogContext(this WebApplication app)
    {
        app.UseMiddleware<RequestLogContextMiddleware>();
        return app;
    }
}
