namespace Yamlbaoth.YbRaw;

/// <summary>
/// One flat row of a <see cref="YbRawTable"/>, keyed by column name (the raw
/// column, which always exists — unlike a field name, which is an alias that,
/// for inter-ybds relation columns, may be absent). This is the import/export
/// pipeline's row form; it is distinct from the data-tree's row type, which is
/// field-name-keyed and carries nested children. A YbRawRow is flat: child
/// rows are handled at the table level, not carried per row.
/// </summary>
public sealed class YbRawRow {
    /// <summary>The row's column values, keyed by column name.</summary>
    public IReadOnlyDictionary<string, object?> Values { get; }

    public YbRawRow(IReadOnlyDictionary<string, object?> values) {
        Values = values;
    }

    /// <summary>
    /// Gets the value of a column, or null when the column is not in the row.
    /// </summary>
    public object? this[string columnName]
        => Values.TryGetValue(columnName, out var value) ? value : null;
}
