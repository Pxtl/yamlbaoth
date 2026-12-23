namespace Yamlbaoth.DataTree;

/// <summary>
/// One row of a data-tree file. Values are keyed by field name (the ybind field
/// name, not necessarily the column name).
/// </summary>
/// <param name="Values">
/// The row's values, keyed by field name.
/// </param>
public sealed class DataRow {
    public IReadOnlyDictionary<string, object?> Values { get; }

    public DataRow(IReadOnlyDictionary<string, object?> values) {
        Values = values;
    }

    /// <summary>
    /// Gets the value of a field, or null when the field is not in the row.
    /// </summary>
    public object? this[string fieldName]
        => Values.TryGetValue(fieldName, out var value) ? value : null;

    /// <summary>
    /// Strict value equality used by the merge strategy: the runtime types must
    /// match and the values must be equal.
    /// </summary>
    public static bool ValuesEqual(object? a, object? b)
        => RowValueComparer.ValuesEqual(a, b);
}
