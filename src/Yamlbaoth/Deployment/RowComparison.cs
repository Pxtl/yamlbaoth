using Yamlbaoth.DataTree;
using Yamlbaoth.YbRaw;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Shared row-difference check used by the in-memory deployment strategies
/// (the SQL-side Merge strategy performs this comparison within the SQL
/// server instead).
/// </summary>
public static class RowComparison {
    /// <summary>
    /// Whether the raw-table row and the target row differ on any non-ignored
    /// field, using strict value semantics.
    /// </summary>
    public static bool AreRowsDifferent(
        YbRawRow rawRow,
        IReadOnlyDictionary<string, object?> dbRow,
        IReadOnlyList<YbindField> fields
    ) {
        foreach (var field in fields) {
            if (!RowValueComparer.ValuesEqual(
                rawRow[field.Column!],
                dbRow[field.Column!])) {
                return true;
            }
        }
        return false;
    }
}
