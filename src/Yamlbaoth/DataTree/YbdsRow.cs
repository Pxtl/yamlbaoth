namespace Yamlbaoth.DataTree;

/// <summary>
/// One row of a table's data-tree file: the row's field values plus its nested
/// child rows. Any row can have children, so the data tree is n-level: a
/// child row is itself a <see cref="YbdsRow"/> and may carry its own children.
/// </summary>
public sealed class YbdsRow : YbRowBase {
    /// <summary>
    /// The row's nested child rows, keyed by the child table's data-tree
    /// name. Values are the child's rows sorted by the child's primary key;
    /// the relation columns are not present, since their values are implied
    /// from the parent row.
    /// </summary>
    public IReadOnlyDictionary<string, IReadOnlyList<YbdsRow>> ChildRows {
        get;
    }

    public YbdsRow(
        IReadOnlyDictionary<string, object?> values,
        IReadOnlyDictionary<string, IReadOnlyList<YbdsRow>> childRows)
        : base(values) {
        ChildRows = childRows;
    }

    /// <summary>
    /// Strict value equality used by the InMemoryMerge strategy: the runtime
    /// types must match and the values must be equal.
    /// </summary>
    public static bool ValuesEqual(object? a, object? b)
        => RowValueComparer.ValuesEqual(a, b);
}
