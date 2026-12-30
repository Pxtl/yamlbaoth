namespace Yamlbaoth.Database;

/// <summary>
/// A forward-only, row-at-a-time reader over a table. Used by the RowReader
/// deployment strategy to co-iterate with the data tree without materializing
/// the full table in memory.
/// </summary>
public interface ITableRowReader : IDisposable {
    /// <summary>
    /// Advances to the next row. Returns false when the table is exhausted.
    /// </summary>
    bool MoveNext();

    /// <summary>
    /// The current row (column name to value), valid after a successful
    /// <see cref="MoveNext"/>.
    /// </summary>
    IReadOnlyDictionary<string, object?> Current { get; }
}
