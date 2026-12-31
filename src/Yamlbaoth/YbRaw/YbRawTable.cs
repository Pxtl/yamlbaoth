namespace Yamlbaoth.YbRaw;

using Yamlbaoth.DataTree;
using Yamlbaoth.YbindModel;

/// <summary>
/// A per-table intermediate in the import/export pipeline: the table's schema
/// (<see cref="Table"/>), its flat rows (<see cref="Rows"/>), and lookup indexes
/// so references can be resolved by primary key or by a relation column
/// (TASK-004).
///
/// For a single-tier (no-alias) ybds, a <see cref="YbRawTable"/> is equivalent
/// to the current YbDs table (the same columns and rows); the pipeline builds
/// one per table and deploys or exports it.
/// </summary>
public sealed class YbRawTable {
    private readonly Dictionary<string, YbdsRow> _byPrimaryKey;

    public YbRawTable(YbindTable table, IEnumerable<YbdsRow> rows) {
        Table = table ?? throw new ArgumentNullException(nameof(table));
        Rows = rows?.ToList() ?? throw new ArgumentNullException(nameof(rows));
        _byPrimaryKey = BuildPrimaryKeyIndex();
    }

    /// <summary>The table's schema.</summary>
    public YbindTable Table { get; }

    /// <summary>The table's flat rows (one per record).</summary>
    public IReadOnlyList<YbdsRow> Rows { get; }

    /// <summary>The table's primary key fields, in schema order.</summary>
    public IReadOnlyList<YbindField> PrimaryKeyFields => Table.PrimaryKeyFields;

    /// <summary>
    /// The row whose primary key values match <paramref name="keyValues"/>
    /// (given in <see cref="PrimaryKeyFields"/> order), or null when none matches.
    /// </summary>
    public YbdsRow? FindByPrimary(params object?[] keyValues) {
        if (keyValues.Length != PrimaryKeyFields.Count) {
            throw new ArgumentException(
                $"Expected {PrimaryKeyFields.Count} primary key value(s); got {keyValues.Length}.",
                nameof(keyValues));
        }

        return _byPrimaryKey.TryGetValue(KeyOf(keyValues), out var row) ? row : null;
    }

    /// <summary>
    /// The rows whose <paramref name="columnName"/> value equals
    /// <paramref name="value"/> (a relation-column lookup, for reference
    /// resolution).
    /// </summary>
    public IReadOnlyList<YbdsRow> FindByColumn(string columnName, object? value) =>
        Rows.Where(row => Equals(row[columnName], value)).ToList();

    private Dictionary<string, YbdsRow> BuildPrimaryKeyIndex() {
        var index = new Dictionary<string, YbdsRow>();
        if (PrimaryKeyFields.Count == 0) {
            return index;
        }

        foreach (var row in Rows) {
            var keyValues = PrimaryKeyFields.Select(f => row[f.Name!]).ToArray();
            index[KeyOf(keyValues)] = row;
        }

        return index;
    }

    private static string KeyOf(object?[] values) =>
        string.Join("\u001f", values.Select(v => v?.ToString() ?? "\u0000null"));
}
