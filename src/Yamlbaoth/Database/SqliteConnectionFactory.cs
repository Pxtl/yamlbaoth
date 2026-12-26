using Microsoft.Data.Sqlite;
using Yamlbaoth;

namespace Yamlbaoth.Database;

/// <summary>
/// The connection factory for <c>SqliteDatabase</c>. A singleton (
/// <see cref="Instance"/>) that hands out open <see cref="SqliteDatabase"/>
/// connections; this is the seam the DatabaseProvider system will build on.
/// </summary>
public sealed class SqliteConnectionFactory {
    /// <summary>
    /// The shared instance.
    /// </summary>
    public static SqliteConnectionFactory Instance { get; } = new();

    private SqliteConnectionFactory() { }

    /// <summary>
    /// Opens an <see cref="SqliteDatabase"/> for the given connection string.
    /// The returned database owns its <see cref="SqliteConnection"/> and
    /// disposes it.
    /// </summary>
    public SqliteDatabase Connect(string connectionString) {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return new SqliteDatabase(connection);
    }
}
