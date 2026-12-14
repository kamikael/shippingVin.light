using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace api.shippingVin.light.Data;

/// <summary>
/// Contextes pour les commandes « dotnet ef », indépendants de Database:Provider :
/// - PostgreSQL : dotnet ef migrations add NomMigration -o Data/Migrations --context AppDbContext
/// - SQLite :     dotnet ef migrations add NomMigration -o Data/Migrations/Sqlite --context SqliteAppDbContext
/// Chaque Epic ajoute sa migration dans les deux dossiers (même nom).
/// </summary>
internal static class DesignTimeConfiguration
{
    public static IConfiguration Load() => new ConfigurationBuilder()
        .SetBasePath(Directory.GetCurrentDirectory())
        .AddJsonFile("appsettings.json", optional: true)
        .AddJsonFile("appsettings.Development.json", optional: true)
        .AddUserSecrets<Program>(optional: true)
        .AddEnvironmentVariables()
        .Build();
}

public sealed class PostgresDesignTimeFactory : IDesignTimeDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext(string[] args)
    {
        // « migrations add » ne se connecte pas ; « database update » utilise la vraie chaîne (user-secrets / variable).
        var connectionString = DesignTimeConfiguration.Load().GetConnectionString("Default")
            ?? "Host=localhost;Database=boitexpress";

        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options);
    }
}

public sealed class SqliteDesignTimeFactory : IDesignTimeDbContextFactory<SqliteAppDbContext>
{
    public SqliteAppDbContext CreateDbContext(string[] args)
    {
        var connectionString = DatabaseSetup.SqliteConnectionString(
            DesignTimeConfiguration.Load().GetConnectionString("Sqlite") ?? "Data Source=App_Data/boitexpress-dev.db",
            Directory.GetCurrentDirectory());

        return new SqliteAppDbContext(new DbContextOptionsBuilder<SqliteAppDbContext>()
            .UseSqlite(connectionString)
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(new SqliteFunctionsInterceptor())
            .Options);
    }
}
