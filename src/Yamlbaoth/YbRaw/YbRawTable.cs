namespace Yamlbaoth.YbRaw;

using Yamlbaoth.DataTree;
using Yamlbaoth.YbindModel;

/// <summary>
/// A per-table intermediate in the import/export pipeline: the table's
/// column-schema (<see cref="Table"/>), its flat rows (<see cref="Rows"/>), and
/// a foreign-key index (<see cref="BuildForeignKeyIndex"/>) for reference
/// resolution (TASK-004).
///
/// A YbRawTable is forward-only, not a search structure: the master list is
/// sorted by primary key and iterated linearly, never searched. A referencing
/// (child) row resolves its reference via <see cref="BuildForeignKeyIndex"/>,
/// a hashtable built the way a database index works.
///
/// For the trivial case — a single-tier ybds (no child nesting) with no column
/// aliasing (each column's name equals its field name) — a YbRawTable is
/// equivalent to the current YbDs table (the same columns and rows). The
/// YbRawTable keys its columns by column name (the raw key, which always
/// exists), not by field name (an alias that, for inter-ybds relation columns,
/// may not exist).
/// </summary>
public sealed class YbRawTable {
    public YbRawTable(YbindTable table, IEnumerable<YbdsRow> rows) {
        Table = table ?? throw new ArgumentNullException(nameof(table));
        var source = rows?.ToList()
            ?? throw new ArgumentNullException(nameof(rows));
        Rows = SortByPrimary(source);
    }

    /// <summary>The table's column-schema.</summary>
    public YbindTable Table { get; }

    /// <summary>
    /// The table's flat rows (the master list), keyed by column name and
    /// sorted by primary key; iterate forward only.
    /// </summary>
    public IReadOnlyList<YbdsRow> Rows { get; }

    /// <summary>The table's primary key fields, in schema order.</summary>
    public IReadOnlyList<YbindField> PrimaryKeyFields => Table.PrimaryKeyFields;

    /// <summary>
    /// Builds a foreign-key index over the table's rows, the way a database
    /// index works: a hashtable from the value of the given columns (the
    /// "column tuple") to the row. A referencing (child) row resolves its
    /// reference by looking up the referenced (parent) row by its key columns.
    /// This is the only index a YbRawTable carries; the master list itself is
    /// forward-only.
    /// </summary>
    /// <remarks>
    /// The key is a placeholder (the given columns' values, joined); the exact
    /// key form — a column tuple, or a Name tuple once columns have Names — is
    /// to be decided.
    /// </remarks>
    public IReadOnlyDictionary<string, YbdsRow> BuildForeignKeyIndex(
        IReadOnlyList<YbindField> columns) {
        columns ??= Array.Empty<YbindField>();
        var index = new Dictionary<string, YbdsRow>(StringComparer.Ordinal);
        foreach (var row in Rows) {
            index[KeyOf(columns.Select(c => row[c.Column!]).ToArray())] = row;
        }

        return index;
    }

    private IReadOnlyList<YbdsRow> SortByPrimary(IReadOnlyList<YbdsRow> rows) {
        var sorted = rows.ToList();
        sorted.Sort((a, b) => CompareByPrimary(a, b));
        return sorted;
    }

    private int CompareByPrimary(YbdsRow a, YbdsRow b) {
        foreach (var field in PrimaryKeyFields) {
            // Ordinal on the string form: a stable total order. The primary
            // key is unique, so this is a deterministic sort; typed ordering
            // (numeric vs string) can be refined once it is needed.
            var cmp = string.CompareOrdinal(
                a[field.Column!]?.ToString() ?? string.Empty,
                b[field.Column!]?.ToString() ?? string.Empty);
            if (cmp != 0) {
                return cmp;
            }
        }

        return 0;
    }

    private static string KeyOf(object?[] values) =>
        string.Join("\u001f", values.Select(v => v?.ToString() ?? "\u0000null"));
}
