using Microsoft.Data.Sqlite;

namespace Yamlbaoth.Database;

/// <summary>
/// The SQLite database provider.
/// </summary>
public sealed class SqliteDatabase : IDatabase {
    private readonly SqliteConnection _connection;
    private SqliteTransaction? _transaction;

    /// <summary>
    /// Wraps an already-opened connection (created by
    /// <see cref="SqliteConnectionFactory.Connect"/>).
    /// </summary>
    internal SqliteDatabase(SqliteConnection connection) {
        _connection = connection;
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
    /// Reads the given table, selecting the provided columns and ordering by
    /// the PK columns (ascending, nulls first, matching the data-tree ordering).
    /// </summary>
    public IReadOnlyList<IReadOnlyDictionary<string, object?>> ReadTable(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> orderByColumns) {
        var rows = new List<IReadOnlyDictionary<string, object?>>();
        using var reader = OpenRowReader(
            tableReference, columns, orderByColumns);
        while (reader.MoveNext()) {
            rows.Add(reader.Current);
        }
        return rows;
    }

    /// <summary>
    /// Opens a forward-only reader over the given table, ordered by the given
    /// columns.
    /// </summary>
    public ITableRowReader OpenRowReader(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> orderByColumns) {
        var quotedColumns = columns.Select(QuoteIdentifier).ToList();
        var orderBy = orderByColumns
            .Select(c => $"{QuoteIdentifier(c)} ASC")
            .ToList();
        var sql = $"SELECT {string.Join(", ", quotedColumns)}"
            + $"\nFROM {QuoteTableReference(tableReference)}";
        if (orderBy.Count > 0) {
            sql += $"\nORDER BY {string.Join(", ", orderBy)}";
        }
        var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        var reader = cmd.ExecuteReader();
        return new SqliteTableRowReader(reader, cmd, columns);
    }

    /// <summary>
    /// Inserts a set of rows with a single statement (bulk insert).
    /// </summary>
    public void BulkInsert(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<object?>> rows) {
        if (rows.Count == 0) {
            return;
        }
        var quotedColumns = columns.Select(QuoteIdentifier).ToList();
        var rowBlocks = new List<string>(rows.Count);
        var parameters = new List<SqliteParameter>();
        var paramIndex = 0;
        foreach (var row in rows) {
            var placeholders = new List<string>(columns.Count);
            for (var i = 0; i < columns.Count; i++) {
                var name = $"@p{paramIndex++}";
                placeholders.Add(name);
                parameters.Add(new SqliteParameter(name, row[i] ?? DBNull.Value));
            }
            rowBlocks.Add($"({string.Join(", ", placeholders)})");
        }
        var sql = $"INSERT INTO {QuoteTableReference(tableReference)}"
            + $" ({string.Join(", ", quotedColumns)})"
            + $"\nVALUES\n{string.Join(",\n", rowBlocks)}";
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
        var sql = $"UPDATE {QuoteTableReference(tableReference)}"
            + $"\nSET {string.Join(", ", sets)}"
            + $"\nWHERE {string.Join(" AND ", where)}";
        Execute(sql, parameters);
    }

    /// <summary>
    /// Updates the named columns of the given rows (matched by primary key).
    /// Rows are split into chunks to respect SQLite's 32766-parameter limit.
    /// Each row's values are in the order of the primary keys followed by the
    /// columns.
    /// </summary>
    public void BulkUpdate(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<object?>> rows) {
        if (rows.Count == 0) {
            return;
        }
        var valueColumns = new List<string>(primaryKeys.Count + columns.Count);
        foreach (var pk in primaryKeys) {
            valueColumns.Add(QuoteIdentifier(pk));
        }
        foreach (var column in columns) {
            valueColumns.Add(QuoteIdentifier(column));
        }
        var sets = columns
            .Select(c => $"{QuoteIdentifier(c)} = v.{QuoteIdentifier(c)}")
            .ToList();
        var where = primaryKeys
            .Select(pk => $"t.{QuoteIdentifier(pk)} = v.{QuoteIdentifier(pk)}")
            .ToList();
        var maxRows = MaxRowsFor(primaryKeys.Count + columns.Count);
        for (var start = 0; start < rows.Count; start += maxRows) {
            var count = Math.Min(maxRows, rows.Count - start);
            var rowBlocks = new List<string>(count);
            var parameters = new List<SqliteParameter>();
            var paramIndex = 0;
            for (var r = start; r < start + count; r++) {
                var row = rows[r];
                var placeholders = new List<string>(row.Count);
                for (var i = 0; i < row.Count; i++) {
                    var name = $"@p{paramIndex}";
                    paramIndex += 1;
                    placeholders.Add(name);
                    parameters.Add(new SqliteParameter(
                        name, row[i] ?? DBNull.Value));
                }
                rowBlocks.Add($"({string.Join(", ", placeholders)})");
            }
            // SQLite 3.46 does not support a column list on an inline derived
            // table (e.g. "FROM (VALUES ...) AS v (id, name)"), so the values
            // are named via a CTE, which does support a column list.
            var sql = $"WITH v ({string.Join(", ", valueColumns)}) AS (VALUES"
                + $"\n{string.Join(",\n", rowBlocks)})"
                + $"\nUPDATE {QuoteTableReference(tableReference)} AS t"
                + $"\nSET {string.Join(", ", sets)}"
                + $"\nFROM v"
                + $"\nWHERE {string.Join(" AND ", where)}";
            Execute(sql, parameters);
        }
    }

    /// <summary>
    /// Deletes a set of rows (by primary key) with a single statement (bulk
    /// delete).
    /// </summary>
    public void BulkDelete(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<IReadOnlyList<object?>> rows) {
        if (rows.Count == 0) {
            return;
        }
        var orParts = new List<string>(rows.Count);
        var parameters = new List<SqliteParameter>();
        var paramIndex = 0;
        foreach (var row in rows) {
            var conds = new List<string>(primaryKeys.Count);
            for (var i = 0; i < primaryKeys.Count; i++) {
                var name = $"@p{paramIndex++}";
                conds.Add($"{QuoteIdentifier(primaryKeys[i])} = {name}");
                parameters.Add(new SqliteParameter(name, row[i] ?? DBNull.Value));
            }
            orParts.Add($"({string.Join(" AND ", conds)})");
        }
        var sql = $"DELETE FROM {QuoteTableReference(tableReference)}"
            + $"\nWHERE {string.Join("\nOR ", orParts)}";
        Execute(sql, parameters);
    }

    public (int Inserts, int Updates, int Deletes) MergeTable(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<IReadOnlyList<object?>> stagingRows,
        bool doInsert,
        bool doUpdate,
        bool doDelete,
        bool isDryRun) {
        const string stagingName = "ybds_merge_staging";
        var target = QuoteTableReference(tableReference);
        var targetName = QuoteIdentifier(
            SplitTableReference(tableReference).Table);
        var sq = QuoteIdentifier(stagingName);
        var cols = columns.Select(QuoteIdentifier).ToList();
        var nonPk = columns
            .Where(c => !primaryKeys.Contains(c))
            .Select(QuoteIdentifier)
            .ToList();
        var pkEq = primaryKeys
            .Select(pk => $"s.{QuoteIdentifier(pk)} = t.{QuoteIdentifier(pk)}")
            .ToList();
        var differs = nonPk
            .Select(c => $"(s.{c} IS NOT t.{c})")
            .ToList();
        var pkEqT = primaryKeys
            .Select(pk => $"s.{QuoteIdentifier(pk)} = {targetName}.{QuoteIdentifier(pk)}")
            .ToList();
        var differsT = nonPk
            .Select(c => $"(s.{c} IS NOT {targetName}.{c})")
            .ToList();

        try {
            ExecuteSql($"DROP TABLE IF EXISTS {sq}");
            ExecuteSql(
                $"CREATE TEMP TABLE {sq} AS SELECT {string.Join(", ", cols)} "
                + $"FROM {target} WHERE 1=0");
            if (stagingRows.Count > 0) {
                var rowBlocks = new List<string>(stagingRows.Count);
                var parameters = new List<SqliteParameter>();
                var idx = 0;
                foreach (var row in stagingRows) {
                    var ph = new List<string>(row.Count);
                    for (var i = 0; i < row.Count; i++) {
                        var name = $"@p{idx++}";
                        ph.Add(name);
                        parameters.Add(
                            new SqliteParameter(name, row[i] ?? DBNull.Value));
                    }
                    rowBlocks.Add($"({string.Join(", ", ph)})");
                }
                Execute(
                    $"INSERT INTO {sq} ({string.Join(", ", cols)}) VALUES\n"
                    + $"{string.Join(",\n", rowBlocks)}",
                    parameters);
            }

            var inserts = 0;
            var updates = 0;
            var deletes = 0;

            if (doInsert) {
                inserts = ScalarInt(
                    $"SELECT COUNT(*) FROM {sq} s WHERE NOT EXISTS "
                    + $"(SELECT 1 FROM {target} t "
                    + $"WHERE {string.Join(" AND ", pkEq)})");
                if (!isDryRun && inserts > 0) {
                    ExecuteSql(
                        $"INSERT INTO {target} ({string.Join(", ", cols)}) "
                        + $"SELECT {string.Join(", ", cols.Select(c => $"s.{c}"))} "
                        + $"FROM {sq} s WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {target} t "
                        + $"WHERE {string.Join(" AND ", pkEq)})");
                }
            }
            if (doDelete) {
                deletes = ScalarInt(
                    $"SELECT COUNT(*) FROM {target} t WHERE NOT EXISTS "
                    + $"(SELECT 1 FROM {sq} s "
                    + $"WHERE {string.Join(" AND ", pkEq)})");
                if (!isDryRun && deletes > 0) {
                    ExecuteSql(
                        $"DELETE FROM {target} WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {sq} s "
                        + $"WHERE {string.Join(" AND ", pkEqT)})");
                }
            }
            if (doUpdate) {
                updates = ScalarInt(
                    $"SELECT COUNT(*) FROM {target} t JOIN {sq} s "
                    + $"ON {string.Join(" AND ", pkEq)} "
                    + $"WHERE {string.Join(" OR ", differs)}");
                if (!isDryRun && updates > 0) {
                    var sets = nonPk
                        .Select(c => $"{c} = (SELECT s.{c} FROM {sq} s "
                            + $"WHERE {string.Join(" AND ", pkEqT)})")
                        .ToList();
                    ExecuteSql(
                        $"UPDATE {target} SET {string.Join(", ", sets)} "
                        + $"WHERE EXISTS (SELECT 1 FROM {sq} s "
                        + $"WHERE {string.Join(" AND ", pkEqT)} "
                        + $"AND {string.Join(" OR ", differsT)})");
                }
            }

            return (inserts, updates, deletes);
        } finally {
            ExecuteSql($"DROP TABLE IF EXISTS {sq}");
        }
    }

    private int ScalarInt(string sql) {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private void ExecuteSql(string sql)
        => Execute(sql, new List<SqliteParameter>());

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

    // SQLite's default build caps a statement at 32766 bound parameters.
    private const int SqliteMaxParameterCount = 32766;

    private static int MaxRowsFor(int paramsPerRow)
        => paramsPerRow == 0
            ? 1
            : Math.Max(1, SqliteMaxParameterCount / paramsPerRow);

    /// <summary>
    /// A forward-only, row-at-a-time wrapper over a <see cref="SqliteDataReader"/>.
    /// </summary>
    private sealed class SqliteTableRowReader : ITableRowReader {
        private readonly SqliteDataReader _reader;
        private readonly SqliteCommand _command;
        private readonly IReadOnlyList<string> _columns;
        private bool _disposed;
        public IReadOnlyDictionary<string, object?> Current { get; private set; }
            = null!;

        public SqliteTableRowReader(
            SqliteDataReader reader,
            SqliteCommand command,
            IReadOnlyList<string> columns) {
            _reader = reader;
            _command = command;
            _columns = columns;
        }

        public bool MoveNext() {
            var ok = _reader.Read();
            if (ok) {
                var row = new Dictionary<string, object?>(_columns.Count);
                for (var i = 0; i < _columns.Count; i++) {
                    row[_columns[i]] =
                        _reader.IsDBNull(i) ? null : _reader.GetValue(i);
                }
                Current = row;
            }
            return ok;
        }

        public void Dispose() {
            if (_disposed) {
                return;
            }
            _disposed = true;
            _reader.Dispose();
            _command.Dispose();
        }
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
