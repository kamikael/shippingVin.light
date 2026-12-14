using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace api.shippingVin.light.Data;

/// <summary>
/// SQLite (développement) : déclare à chaque ouverture de connexion la fonction f_unaccent, que PostgreSQL reçoit
/// par migration. Les requêtes de recherche fonctionnent ainsi sans changement sur les deux bases.
/// </summary>
public sealed class SqliteFunctionsInterceptor : DbConnectionInterceptor
{
    public override void ConnectionOpened(DbConnection connection, ConnectionEndEventData eventData) => Register(connection);

    public override Task ConnectionOpenedAsync(DbConnection connection, ConnectionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        Register(connection);
        return Task.CompletedTask;
    }

    /// <summary>Aussi utilisé par les tests (connexion en mémoire ouverte hors d'EF).</summary>
    public static void Register(DbConnection connection)
    {
        if (connection is SqliteConnection sqlite)
        {
            sqlite.CreateFunction<string?, string?>(
                SearchFunctions.UnaccentFunctionName,
                text => text is null ? null : SearchFunctions.RemoveAccents(text),
                isDeterministic: true);
        }
    }
}
