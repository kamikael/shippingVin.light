using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace api.shippingVin.light.Data;

public enum DatabaseProvider
{
    Postgres,
    Sqlite,
}

/// <summary>
/// Choix de la base (clé « Database:Provider ») :
/// - Postgres (par défaut, production) : chaîne ConnectionStrings:Default, migrations Data/Migrations ;
/// - Sqlite (développement) : chaîne ConnectionStrings:Sqlite, fichier local, migrations Data/Migrations/Sqlite
///   appliquées automatiquement au démarrage.
/// </summary>
public static class DatabaseSetup
{
    public const string ProviderKey = "Database:Provider";

    public static DatabaseProvider GetDatabaseProvider(this IConfiguration configuration) =>
        configuration[ProviderKey] is { Length: > 0 } value
            ? Enum.Parse<DatabaseProvider>(value, ignoreCase: true)
            : DatabaseProvider.Postgres;

    public static WebApplicationBuilder AddAppDatabase(this WebApplicationBuilder builder)
    {
        var configuration = builder.Configuration;
        var provider = configuration.GetDatabaseProvider();

        if (provider == DatabaseProvider.Sqlite)
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException("SQLite est réservé au développement : utilisez Database:Provider = Postgres.");
            }

            var connectionString = SqliteConnectionString(
                configuration.GetConnectionString("Sqlite") ?? "Data Source=App_Data/boitexpress-dev.db",
                builder.Environment.ContentRootPath);

            builder.Services.AddDbContext<AppDbContext, SqliteAppDbContext>(options => options
                .UseSqlite(connectionString)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(new SqliteFunctionsInterceptor()));
            return builder;
        }

        // Chaîne de connexion hors du code : user-secrets en développement, variable ConnectionStrings__Default ailleurs.
        var postgres = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "Chaîne de connexion 'Default' manquante. En local : dotnet user-secrets set \"ConnectionStrings:Default\" \"Host=...;Database=...;Username=...;Password=...\"");

        builder.Services.AddDbContext<AppDbContext>(options => options
            .UseNpgsql(postgres, npgsql => npgsql.EnableRetryOnFailure())
            .UseSnakeCaseNamingConvention());
        return builder;
    }

    /// <summary>SQLite : applique les migrations au démarrage (base locale de développement). Sans effet sur PostgreSQL.</summary>
    public static async Task MigrateDevelopmentDatabaseAsync(this WebApplication app)
    {
        if (app.Configuration.GetDatabaseProvider() != DatabaseProvider.Sqlite)
        {
            return;
        }

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.MigrateAsync();
        app.Logger.LogInformation("Base SQLite de développement à jour : {DataSource}", db.Database.GetDbConnection().DataSource);
    }

    /// <summary>Chemin du fichier relatif à la racine du projet (et non au dossier courant), dossier créé au besoin.</summary>
    public static string SqliteConnectionString(string connectionString, string contentRoot)
    {
        var csb = new SqliteConnectionStringBuilder(connectionString);
        if (csb.DataSource != ":memory:" && !Path.IsPathRooted(csb.DataSource))
        {
            csb.DataSource = Path.GetFullPath(Path.Combine(contentRoot, csb.DataSource));
        }

        if (Path.GetDirectoryName(csb.DataSource) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }

        return csb.ToString();
    }
}
