using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Validates row values against the type and nullity constraints declared on a
/// table's fields, so deploy and export fail loudly on a constraint violation.
/// </summary>
internal static class ConstraintValidator {
    /// <summary>
    /// The runtime CLR type each declared column type maps to. Both SQLite and
    /// the data-tree reader surface values with these runtime types.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, Type> Types =
        new Dictionary<string, Type> {
            ["text"] = typeof(string),
            ["integer"] = typeof(long),
            ["real"] = typeof(double),
            ["boolean"] = typeof(bool),
            ["blob"] = typeof(byte[]),
        };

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
            if (field.Type is not null
                && Types.TryGetValue(field.Type, out var expected)
                && !expected.IsInstanceOfType(value)) {
                throw new YamlbaothException(
                    $"value of field '{field.Name}' of table '{table}' is of "
                    + $"type {value.GetType().Name}, but the column is "
                    + $"declared as '{field.Type}'");
            }
        }
    }
}
