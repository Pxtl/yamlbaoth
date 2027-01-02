namespace Yamlbaoth;

/// <summary>
/// A yamlbaoth row: a key→value <see cref="Values"/> map with value-or-null
/// lookup by key. Shared by the raw-table row (keyed by column name) and the
/// data-tree row (keyed by field name) so the primary-key ordering is typed
/// over the row, preventing a raw row from being compared to a data-tree row.
/// </summary>
public abstract class YbRowBase {
    /// <summary>
    /// The row's values, keyed by the row's key (a column name for a raw-table
    /// row, a field name for a data-tree row).
    /// </summary>
    public IReadOnlyDictionary<string, object?> Values { get; }

    protected YbRowBase(IReadOnlyDictionary<string, object?> values) {
        Values = values;
    }

    /// <summary>
    /// Gets the value of a key, or null when the key is not in the row.
    /// </summary>
    public object? this[string name]
        => Values.TryGetValue(name, out var value) ? value : null;
}
