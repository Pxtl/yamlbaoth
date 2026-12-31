namespace Yamlbaoth.Database;

/// <summary>
/// The database provider abstraction. Concrete implementations (SQLite,
/// MySQL, MS SQL, PostgreSQL) provide DDL/DML operations against their
/// respective database engines.
/// </summary>
public interface IDatabase : IDisposable {
    /// <summary>
    /// Whether the given table exists in the database.
    /// </summary>
    bool TableExists(string tableReference);

    /// <summary>
    /// The columns of the given table, in database order.
    /// </summary>
    IReadOnlyList<string> GetColumns(string tableReference);

    /// <summary>
    /// Reads rows from the given table, selecting the given columns.
    /// </summary>
    IReadOnlyList<IReadOnlyDictionary<string, object?>> ReadTable(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> orderByColumns);

    /// <summary>
    /// Opens a forward-only, row-at-a-time reader over the given table,
    /// ordered by the given columns. Used by the RowReader deployment
    /// strategy to co-iterate with the data tree without materializing the
    /// full table.
    /// </summary>
    ITableRowReader OpenRowReader(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> orderByColumns);

    /// <summary>
    /// Merges <paramref name="stagingRows"/> (the data-tree rows, in
    /// <paramref name="columns"/> order) into the target table within the SQL
    /// server. Returns the insert/update/delete counts. When
    /// <paramref name="isDryRun"/> is true, the counts are computed but no
    /// changes are applied.
    /// </summary>
    (int Inserts, int Updates, int Deletes) MergeTable(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<IReadOnlyList<object?>> stagingRows,
        bool doInsert,
        bool doUpdate,
        bool doDelete,
        bool isDryRun);

    /// <summary>
    /// Inserts the given rows into the given table.
    /// </summary>
    void BulkInsert(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<object?>> rows);

    /// <summary>
    /// Inserts a single row into the given table. Implementations without a
    /// native single-row insert may delegate to
    /// <see cref="BulkInsert"/>.
    /// </summary>
    void InsertRow(
        string tableReference,
        IReadOnlyList<string> columns,
        IReadOnlyList<object?> values);

    /// <summary>
    /// Updates the row with the given primary-key values.
    /// </summary>
    void UpdateRow(
        string tableReference,
        IReadOnlyList<ColumnValue> values,
        IReadOnlyList<ColumnValue> primaryKeys);

    /// <summary>
    /// Updates the named columns of the given rows (matched by primary key)
    /// with a single statement (bulk update). Each row's values are in the
    /// order of the primary keys followed by the columns.
    /// </summary>
    void BulkUpdate(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<string> columns,
        IReadOnlyList<IReadOnlyList<object?>> rows);

    /// <summary>
    /// Deletes the rows with the given primary-key values.
    /// </summary>
    void BulkDelete(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<IReadOnlyList<object?>> rows);

    /// <summary>
    /// Deletes the single row with the given primary-key values.
    /// Implementations without a native single-row delete may delegate to
    /// <see cref="BulkDelete"/>.
    /// </summary>
    void DeleteRow(
        string tableReference,
        IReadOnlyList<string> primaryKeys,
        IReadOnlyList<object?> primaryKeyValues);

    /// <summary>
    /// Begins a transaction.
    /// </summary>
    void BeginTransaction();

    /// <summary>
    /// Commits the current transaction.
    /// </summary>
    void CommitTransaction();

    /// <summary>
    /// Rolls back the current transaction.
    /// </summary>
    void RollbackTransaction();
}
