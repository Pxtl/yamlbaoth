using PxtlCa.Collections;
using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbRaw;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// A primary-key value used to match rows between the data tree and the
/// database. Backed by a <see cref="StructList{T}"/> for value semantics and
/// equality; values are compared with the data-tree value rules (see
/// <see cref="RowValueComparer.ValuesEqual"/>).
/// </summary>
public readonly struct PkKey : IEquatable<PkKey> {
    private readonly StructList<object?> _values;

    public PkKey(IEnumerable<object?> values) {
        _values = new StructList<object?>(values);
    }

    /// <summary>
    /// The key for a raw-table row (column-name-keyed), in the table's
    /// primary-key column order.
    /// </summary>
    public static PkKey FromYbRawRow(YbRawRow row, YbindTable table) {
        var values = table.PrimaryKeyFields.Select(f => row[f.Column!]).ToList();
        return new PkKey(values);
    }

    /// <summary>
    /// The key for a database row, in the table's primary-key column order.
    /// </summary>
    public static PkKey FromDatabaseRow(
        IReadOnlyDictionary<string, object?> row,
        YbindTable table) {
        var values = table.PrimaryKeyFields.Select(f => row[f.Column!]).ToList();
        return new PkKey(values);
    }

    public bool Equals(PkKey other) {
        if (_values.Count != other._values.Count) {
            return false;
        }
        for (var i = 0; i < _values.Count; i++) {
            if (!RowValueComparer.ValuesEqual(_values[i], other._values[i])) {
                return false;
            }
        }
        return true;
    }

    public override bool Equals(object? obj)
        => obj is PkKey other && Equals(other);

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
            .Select((f, i) => new ColumnValue(f.Column!, values[i]))
            .ToList();
    }

    public override string ToString()
        => string.Join(", ", _values.Select(v => v?.ToString() ?? "null"));

    private static int ValueHash(object? value) {
        switch (value) {
            case null:
                return 0;
            case long l:
                return (int)(l ^ (l >> 32));
            case double d:
                return d.GetHashCode();
            case bool b:
                return b ? 1 : 2;
            case string s:
                return s.GetHashCode();
            case byte[] bytes:
                unchecked {
                    var h = 17;
                    foreach (var byteValue in bytes) {
                        h = h * 31 + byteValue;
                    }
                    return h;
                }
            default:
                return value.GetHashCode();
        }
    }
}
