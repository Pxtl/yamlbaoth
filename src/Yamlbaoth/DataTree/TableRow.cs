namespace Yamlbaoth.DataTree;

/// <summary>
/// One row of a table's data-tree file: the row's field values plus its
/// nested child rows.
/// </summary>
public sealed class TableRow {
    public IReadOnlyDictionary<string, object?> Values { get; }

    /// <summary>
    /// The row's nested child rows, keyed by the child table's data-tree
    /// name. Values are the child's rows sorted by the child's primary key;
    /// the relation columns are not present, since their values are implied
    /// from the parent row.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<DataTreeRow>> ChildRows {
        get;
    }

    public TableRow(
        IReadOnlyDictionary<string, object?> values,
        IReadOnlyDictionary<string, IReadOnlyList<DataTreeRow>> childRows) {
        Values = values;
        ChildRows = childRows;
    }

    /// <summary>
    /// Gets the value of a field, or null when the field is not in the row.
    /// </summary>
    public object? this[string fieldName]
        => Values.TryGetValue(fieldName, out var value) ? value : null;
}
