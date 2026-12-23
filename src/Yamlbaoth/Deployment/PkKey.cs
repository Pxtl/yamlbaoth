using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// A primary-key value used to match rows between the data tree and the
/// database.
/// </summary>
public readonly struct PkKey : IEquatable<PkKey> {
    private readonly object?[] _values;

    public PkKey(IEnumerable<object?> values) {
        _values = values.ToArray();
    }

    /// <summary>
    /// The key for a data-tree row, in the table's primary-key field order.
    /// </summary>
    public static PkKey FromDataRow(DataRow row, YbindTable table) {
        var values = table.PrimaryKeyFields.Select(f => row[f.Name]).ToList();
        return new PkKey(values);
    }

    /// <summary>
    /// The key for a database row, in the table's primary-key column order.
    /// </summary>
    public static PkKey FromDatabaseRow(
        IReadOnlyDictionary<string, object?> row,
        YbindTable table) {
        var values = table.PrimaryKeyFields.Select(f => row[f.Column]).ToList();
        return new PkKey(values);
    }

    public bool Equals(PkKey other) {
        if (_values.Length != other._values.Length) {
            return false;
        }
        for (var i = 0; i < _values.Length; i++) {
            if (!RowValueComparer.ValuesEqual(_values[i], other._values[i])) {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object? obj) => obj is PkKey other && Equals(other);

    public override int GetHashCode() {
        unchecked {
            var hash = 17;
            foreach (var value in _values) {
                hash = hash * 31 + ValueHash(value);
            }
            return hash;
        }
    }

    /// <summary>
    /// The key's values as column/value pairs of the table's primary-key
    /// columns, for the row operations of <c>SqliteDatabase</c>.
    /// </summary>
    public IReadOnlyList<ColumnValue> ToColumnValues(YbindTable table) {
        var values = _values;
        return table.PrimaryKeyFields
            .Select((f, i) => new ColumnValue(f.Column, values[i]))
            .ToList();
    }

    public override string ToString()
        => string.Join(", ", _values.Select(v => v?.ToString() ?? "null"));

    private static int ValueHash(object? value) {
        if (value is null) {
            return 0;
        }
        if (value is byte[] bytes) {
            var hash = 17;
            foreach (var b in bytes) {
                hash = hash * 31 + b;
            }
            return hash;
        }
        return value.GetHashCode();
    }
}
