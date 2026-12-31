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
        IReadOnlyList<string> orderByColumns
    ) {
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
        IReadOnlyList<string> orderByColumns
    ) {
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
        IReadOnlyList<IReadOnlyList<object?>> rows
    ) {
        var quotedColumns = columns.Select(QuoteIdentifier).ToList();
        BulkInsertQuoted(
            QuoteTableReference(tableReference), quotedColumns, rows);
    }

    // SQLite's default max bound parameters per statement
    // (SQLITE_MAX_VARIABLE_NUMBER).
    private const int MaxParamsPerStatement = 999;

    private void BulkInsertQuoted(
        string quotedTable,
        IReadOnlyList<string> quotedColumns,
        IReadOnlyList<IReadOnlyList<object?>> rows
    ) {
        if (rows.Count == 0) {
            return;
        }
        var colsQtd = string.Join(", ", quotedColumns);
        // Chunk rows so no single statement exceeds the max param count.
        var batch = Math.Max(1, MaxParamsPerStatement / Math.Max(1, quotedColumns.Count));
        for (var start = 0; start < rows.Count; start += batch) {
            var rowBlocks = new List<string>();
            var parameters = new List<SqliteParameter>();
            var paramIndex = 0;
            for (var i = start; i < Math.Min(start + batch, rows.Count); i++) {
                var row = rows[i];
                var placeholders = new List<string>(row.Count);
                for (var c = 0; c < row.Count; c++) {
                    var name = $"@p{paramIndex++}";
                    placeholders.Add(name);
                    parameters.Add(new SqliteParameter(name, row[c] ?? DBNull.Value));
                }
                rowBlocks.Add($"({string.Join(", ", placeholders)})");
            }
            var sql = $"INSERT INTO {quotedTable}"
                + $" ({colsQtd})"
                + $"\nVALUES\n{string.Join(",\n", rowBlocks)}";
            Execute(sql, parameters);
        }
    }

    /// <summary>
    /// Updates the named columns of the row identified by the primary key.
    /// </summary>
    public void UpdateRow(
        string tableReference,
        IReadOnlyList<ColumnValue> values,
        IReadOnlyList<ColumnValue> primaryKeys
    ) {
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
        IReadOnlyList<IReadOnlyList<object?>> rows
    ) {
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
        IReadOnlyList<IReadOnlyList<object?>> rows
    ) {
        if (rows.Count == 0) {
            return;
        }
        var tableQtd = QuoteTableReference(tableReference);
        // Chunk rows so no single statement exceeds the max param count.
        var batch = Math.Max(1, MaxParamsPerStatement / Math.Max(1, primaryKeys.Count));
        for (var start = 0; start < rows.Count; start += batch) {
            var orParts = new List<string>();
            var parameters = new List<SqliteParameter>();
            var paramIndex = 0;
            for (var i = start; i < Math.Min(start + batch, rows.Count); i++) {
                var row = rows[i];
                var conds = new List<string>(primaryKeys.Count);
                for (var c = 0; c < primaryKeys.Count; c++) {
                    var name = $"@p{paramIndex++}";
                    conds.Add($"{QuoteIdentifier(primaryKeys[c])} = {name}");
                    parameters.Add(new SqliteParameter(name, row[c] ?? DBNull.Value));
                }
                orParts.Add($"({string.Join(" AND ", conds)})");
            }
            var sql = $"DELETE FROM {tableQtd}"
                + $"\nWHERE {string.Join("\nOR ", orParts)}";
            Execute(sql, parameters);
        }
    }

    public void InsertRow(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<object?> values
    ) {
        var columnQtd = columns.Select(QuoteIdentifier).ToList();
        var placeholders = values.Select((_, i) => $"@p{i}").ToList();
        var sql =
            $"INSERT INTO {QuoteTableReference(tableReference)} "
            + $"({string.Join(", ", columnQtd)}) "
            + $"VALUES ({string.Join(", ", placeholders)})";
        var parameters = values
            .Select((v, i) => new SqliteParameter($"@p{i}", v ?? DBNull.Value))
            .ToList();
        Execute(sql, parameters);
    }

    public void DeleteRow(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<object?> primaryKeyValues
    ) {
        var where = primaryKeys
            .Select((pk, i) => $"{QuoteIdentifier(pk)} = @p{i}")
            .ToList();
        var sql =
            $"DELETE FROM {QuoteTableReference(tableReference)} "
            + $"WHERE {string.Join(" AND ", where)}";
        var parameters = primaryKeyValues
            .Select((v, i) => new SqliteParameter($"@p{i}", v ?? DBNull.Value))
            .ToList();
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
        bool isDryRun
    ) {
        const string stagingName = "ybds_merge_staging";
        var targetTableQtd = QuoteTableReference(tableReference);
        var stagingTableQtd = QuoteIdentifier(stagingName);
        var colsQtd = columns.Select(QuoteIdentifier).ToList();
        var bodyColsQtd = columns
            .Where(c => !primaryKeys.Contains(c))
            .Select(QuoteIdentifier)
            .ToList();
        // Staging is aliased `s` and the target is aliased `t` in every query below.
        var pkEqualitySql = primaryKeys
            .Select(pk => $"s.{QuoteIdentifier(pk)} = t.{QuoteIdentifier(pk)}")
            .ToList();
        var bodyHasDifferencesSql = bodyColsQtd
            .Select(c => $"(s.{c} IS NOT t.{c})")
            .ToList();

        try {
            // #region Load the staging temp table
            ExecuteSql($"DROP TABLE IF EXISTS {stagingTableQtd}");
            ExecuteSql(
                $"CREATE TEMP TABLE {stagingTableQtd} AS SELECT {string.Join(", ", colsQtd)} "
                + $"FROM {targetTableQtd} WHERE 1=0");
            BulkInsertQuoted(stagingTableQtd, colsQtd, stagingRows);
            // #endregion

            var insertCt = 0;
            var updateCt = 0;
            var deleteCt = 0;

            if (doInsert) {
                if (isDryRun) {
                    insertCt = QueryInt(
                        $"SELECT COUNT(*) FROM {stagingTableQtd} s WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {targetTableQtd} t "
                        + $"WHERE {string.Join(" AND ", pkEqualitySql)})");
                } else {
                    insertCt = ExecuteSql(
                        $"INSERT INTO {targetTableQtd} ({string.Join(", ", colsQtd)}) "
                        + $"SELECT {string.Join(", ", colsQtd.Select(c => $"s.{c}"))} "
                        + $"FROM {stagingTableQtd} s WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {targetTableQtd} t "
                        + $"WHERE {string.Join(" AND ", pkEqualitySql)})");
                }
            }
            if (doDelete) {
                if (isDryRun) {
                    deleteCt = QueryInt(
                        $"SELECT COUNT(*) FROM {targetTableQtd} t WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {stagingTableQtd} s "
                        + $"WHERE {string.Join(" AND ", pkEqualitySql)})");
                } else {
                    deleteCt = ExecuteSql(
                        $"DELETE FROM {targetTableQtd} AS t WHERE NOT EXISTS "
                        + $"(SELECT 1 FROM {stagingTableQtd} s "
                        + $"WHERE {string.Join(" AND ", pkEqualitySql)})");
                }
            }
            if (doUpdate) {
                if (isDryRun) {
                    updateCt = QueryInt(
                        $"SELECT COUNT(*) FROM {targetTableQtd} t JOIN {stagingTableQtd} s "
                        + $"ON {string.Join(" AND ", pkEqualitySql)} "
                        + $"WHERE {string.Join(" OR ", bodyHasDifferencesSql)}");
                } else {
                    var setClauses = bodyColsQtd
                        .Select(c => $"{c} = s.{c}")
                        .ToList();
                    updateCt = ExecuteSql(
                        $"UPDATE {targetTableQtd} AS t SET {string.Join(", ", setClauses)} "
                        + $"FROM {stagingTableQtd} s "
                        + $"WHERE {string.Join(" AND ", pkEqualitySql)} "
                        + $"AND {string.Join(" OR ", bodyHasDifferencesSql)}");
                }
            }

            return (insertCt, updateCt, deleteCt);
        } finally {
            ExecuteSql($"DROP TABLE IF EXISTS {stagingTableQtd}");
        }
    }

    private int QueryInt(string sql) {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private int ExecuteSql(string sql)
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

    private int Execute(string sql, List<SqliteParameter> parameters) {
        using var cmd = _connection.CreateCommand();
        cmd.CommandText = sql;
        foreach (var p in parameters) {
            cmd.Parameters.Add(p);
        }
        return cmd.ExecuteNonQuery();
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
            IReadOnlyList<string> columns
            ) {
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
        string reference
    ) {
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
