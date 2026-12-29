using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Validates row values against the type and nullity constraints declared on a
/// table's fields, so deploy and export fail loudly on a constraint violation.
/// </summary>
internal static class ConstraintValidator {
    /// <summary>
    /// Whether a non-null <paramref name="value"/> is acceptable for a column
    /// declared as <paramref name="type"/>. <see cref="ColumnType.Any"/>
    /// accepts any non-null value.
    /// </summary>
    private static bool ValueMatches(ColumnType type, object value) =>
        type switch {
            ColumnType.Any => true,
            ColumnType.String => value is string,
            ColumnType.Integer => value is long,
            ColumnType.Double => value is double,
            ColumnType.Boolean => value is bool,
            ColumnType.Uuid => IsUuid(value),
            ColumnType.Blob => value is byte[],
            _ => false,
        };

    /// <summary>
    /// Whether <paramref name="value"/> is a Guid in the C#/MSSQL "D" string
    /// storage format (e.g. <c>00000000-0000-0000-0000-000000000000</c>).
    /// </summary>
    private static bool IsUuid(object value) =>
        value is string s
        && Guid.TryParse(s, out var g)
        && g.ToString("D") == s;

    /// <summary>
    /// Validates the <paramref name="values"/> of one row of
    /// <paramref name="table"/> against <paramref name="fields"/>, throwing
    /// <see cref="YamlbaothException"/> when a value violates a declared type or
    /// nullity constraint.
    /// </summary>
    public static void ValidateRow(
        string table,
        IReadOnlyList<YbindField> fields,
        IReadOnlyDictionary<string, object?> values) {
        foreach (var field in fields) {
            values.TryGetValue(field.Name!, out var value);
            if (value is null) {
                if (!field.Nullable) {
                    throw new YamlbaothException(
                        $"value of field '{field.Name}' of table '{table}' "
                        + "is null, but the column is not nullable");
                }
                continue;
            }
            if (!ValueMatches(field.Type, value)) {
                throw new YamlbaothException(
                    $"value of field '{field.Name}' of table '{table}' is of "
                    + $"type {value.GetType().Name}, but the column is "
                    + $"declared as '{field.Type.ToString().ToLowerInvariant()}'"
                    );
            }
        }
    }
}
