using Microsoft.Data.Sqlite;

namespace Yamlbaoth.Database;

/// <summary>
/// A connection to the SQLite database used by the deploy and export
/// operations.
/// </summary>
public sealed class SqliteDatabase : IDisposable {
    private readonly SqliteConnection _connection;
    private SqliteTransaction? _transaction;

    public SqliteDatabase(string connectionString) {
        _connection = new SqliteConnection(connectionString);
        _connection.Open();
    }

    /// <summary>
    /// Whether the table (in <c>schema.tablename</c> form) exists in the
    /// database.
    /// </summary>
    public bool TableExists(string tableReference) {
        var (schema, table) = SplitTableReference(tableReference);
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            $"SELECT name FROM {QuoteIdentifier(schema)}.\"sqlite_master\" "
            + "WHERE type = 'table' AND name = @t";
        cmd.Parameters.Add(new SqliteParameter("@t", table));
        var result = cmd.ExecuteScalar();
        return result is string name && name == table;
    }

    /// <summary>
    /// The column names of the table, in database order.
    /// </summary>
    public IReadOnlyList<string> GetColumns(string tableReference) {
        var (schema, table) = SplitTableReference(tableReference);
        using var cmd = _connection.CreateCommand();
        cmd.CommandText =
            $"PRAGMA {QuoteIdentifier(schema)}.table_info({QuoteIdentifier(table)})";
        using var reader = cmd.ExecuteReader();
        var columns = new List<string>();
        while (reader.Read()) {
            columns.Add((string)reader["name"]);
        }
        return columns;
    }

    /// <summary>
    /// Reads the named columns of a table, ordered by the named primary-key
    /// columns (ascending, nulls first, matching the data-tree ordering).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object?>> ReadTable(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> orderByColumns) {
        var quotedColumns = columns.Select(QuoteIdentifier).ToList();
        var orderBy = orderByColumns
            .Select(c => $"{QuoteIdentifier(c)} ASC")
            .ToList();
        var sql = $"SELECT {string.Join(", ", quotedColumns)} "
            + $"FROM {QuoteTableReference(tableReference)}";
        if (orderBy.Count > 0) {
            sql += $" ORDER BY {string.Join(", ", orderBy)}";
        }
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        using var reader = cmd.ExecuteReader();
        var rows = new List<Dictionary<string, object?>>();
        while (reader.Read()) {
            var row = new Dictionary<string, object?>();
            for (var i = 0; i < columns.Count; i++) {
                row[columns[i]] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            }
            rows.Add(row);
        }
        return rows;
    }

    /// <summary>
    /// Inserts one row.
    /// </summary>
    public void InsertRow(
        string tableReference,
        IReadOnlyList<ColumnValue> values) {
        var columns = values.Select(v => QuoteIdentifier(v.Column)).ToList();
        var parameters = values
            .Select((v, i) => new SqliteParameter($"@p{i}", v.Value ?? DBNull.Value))
            .ToList();
        var sql = $"INSERT INTO {QuoteTableReference(tableReference)} "
            + $"({string.Join(", ", columns)}) "
            + $"VALUES ({string.Join(", ", parameters.Select(p => p.ParameterName))})";
        Execute(sql, parameters);
    }

    /// <summary>
    /// Updates the named columns of the row identified by the primary key.
    /// </summary>
    public void UpdateRow(
        string tableReference,
        IReadOnlyList<ColumnValue> values,
        IReadOnlyList<ColumnValue> primaryKeys) {
        if (values.Count == 0) {
            return;
        }
        var sets = values
            .Select((v, i) => $"{QuoteIdentifier(v.Column)} = @p{i}")
            .ToList();
        var where = primaryKeys
            .Select((v, i) => $"{QuoteIdentifier(v.Column)} = @k{i}")
            .ToList();
        var parameters = values
            .Select((v, i) => new SqliteParameter($"@p{i}", v.Value ?? DBNull.Value))
            .ToList();
        parameters.AddRange(primaryKeys
            .Select((v, i) => new SqliteParameter($"@k{i}", v.Value ?? DBNull.Value)));
        var sql = $"UPDATE {QuoteTableReference(tableReference)} "
            + $"SET {string.Join(", ", sets)} "
            + $"WHERE {string.Join(" AND ", where)}";
        Execute(sql, parameters);
    }

    /// <summary>
    /// Deletes the row identified by the primary key.
    /// </summary>
    public void DeleteRow(
        string tableReference,
        IReadOnlyList<ColumnValue> primaryKeys) {
        var where = primaryKeys
            .Select((v, i) => $"{QuoteIdentifier(v.Column)} = @p{i}")
            .ToList();
        var parameters = primaryKeys
            .Select((v, i) => new SqliteParameter($"@p{i}", v.Value ?? DBNull.Value))
            .ToList();
        var sql = $"DELETE FROM {QuoteTableReference(tableReference)} "
            + $"WHERE {string.Join(" AND ", where)}";
        Execute(sql, parameters);
    }

    /// <summary>
    /// Starts a transaction spanning the whole operation.
    /// </summary>
    public void BeginTransaction() {
        _transaction = _connection.BeginTransaction();
    }

    /// <summary>
    /// Commits the current transaction (no-op when none is active).
    /// </summary>
    public void CommitTransaction() {
        _transaction?.Commit();
        _transaction?.Dispose();
        _transaction = null;
    }

    /// <summary>
    /// Rolls back the current transaction (no-op when none is active).
    /// </summary>
    public void RollbackTransaction() {
        if (_transaction != null) {
            try {
                _transaction.Rollback();
            } finally {
                _transaction.Dispose();
                _transaction = null;
            }
        }
    }

    public void Dispose() {
        RollbackTransaction();
        _connection.Dispose();
    }

    private void Execute(string sql, List<SqliteParameter> parameters) {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var p in parameters) {
            cmd.Parameters.Add(p);
        }
        cmd.ExecuteNonQuery();
    }

    // MARK: - identifier handling

    internal static (string Schema, string Table) SplitTableReference(
        string reference) {
        var idx = reference.LastIndexOf('.');
        if (idx < 0) {
            throw new YamlbaothException(
                $"table '{reference}' must be in 'schema.tablename' form");
        }
        return (reference.Substring(0, idx), reference.Substring(idx + 1));
    }

    internal static string QuoteIdentifier(string identifier)
        => "\"" + identifier.Replace("\"", "\"\"") + "\"";

    private static string QuoteTableReference(string reference) {
        var (schema, table) = SplitTableReference(reference);
        return QuoteIdentifier(schema) + "." + QuoteIdentifier(table);
    }
}
