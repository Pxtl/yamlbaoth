namespace Yamlbaoth.DataTree;

/// <summary>
/// Value semantics for data-tree values: strict equality (as used by the
/// InMemoryMerge strategy) and a total ordering (as used to sort rows by
/// primary key).
/// </summary>
public static class RowValueComparer {
    /// <summary>
    /// Strict equality: both null, or same runtime type and equal values.
    /// </summary>
    public static bool ValuesEqual(object? a, object? b) {
        if (ReferenceEquals(a, b)) {
            return true;
        }
        if (a is null || b is null) {
            return false;
        }
        if (a.GetType() != b.GetType()) {
            return false;
        }
        if (a is byte[] bytesA) {
            return bytesA.SequenceEqual((byte[])b!);
        }
        return a.Equals(b);
    }

    /// <summary>
    /// Total ordering over data-tree values:
    /// nulls first, then numerics (long and double inter-compared as doubles),
    /// then booleans, then strings (ordinal), then blobs (ordinal bytes).
    /// </summary>
    public static int Compare(object? a, object? b) {
        if (ReferenceEquals(a, b)) {
            return 0;
        }
        var rankA = a is null ? 0 : Rank(a);
        var rankB = b is null ? 0 : Rank(b);
        if (rankA != rankB) {
            return rankA.CompareTo(rankB);
        }
        if (a is null) {
            return 0;
        }
        switch (a) {
            case long:
                return CompareNumeric(a, b!);
            case double:
                return CompareNumeric(a, b!);
            case bool:
                return ((bool)a).CompareTo((bool)b!);
            case string:
                return string.CompareOrdinal((string)a!, (string)b!);
            case byte[]:
                return CompareBlobs((byte[])a!, (byte[])b!);
            default:
                throw new YamlbaothException(
                    $"unsupported data-tree value type '{a.GetType().Name}'");
        }
    }

    private static int CompareNumeric(object a, object b) {
        // long and double inter-compare as doubles; equal doubles tiebreak by type
        // so the ordering is total.
        var da = a switch {
            long l => (double)l,
            double d => d,
            _ => throw new YamlbaothException($"not numeric: '{a.GetType().Name}'"),
        };
        var db = b switch {
            long l => (double)l,
            double d => d,
            _ => throw new YamlbaothException($"not numeric: '{b.GetType().Name}'"),
        };
        var cmp = da.CompareTo(db);
        if (cmp != 0) {
            return cmp;
        }
        if (a.GetType() == b.GetType()) {
            return 0;
        }
        return a is long ? -1 : 1;
    }

    /// <summary>
    /// Orders two rows by their primary-key keys (in order), using
    /// <see cref="Compare"/> per key. Reused wherever rows must be ordered by
    /// primary key. Missing keys compare as null.
    /// </summary>
    public static int CompareRows(
        IReadOnlyDictionary<string, object?> left,
        IReadOnlyDictionary<string, object?> right,
        IReadOnlyList<string> primaryKeys) {
        foreach (var pk in primaryKeys) {
            var cmp = Compare(ValueOf(left, pk), ValueOf(right, pk));
            if (cmp != 0) {
                return cmp;
            }
        }
        return 0;
    }

    private static object? ValueOf(
        IReadOnlyDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value) ? value : null;

    private static int CompareBlobs(byte[] a, byte[] b) {
        var len = Math.Min(a.Length, b.Length);
        for (var i = 0; i < len; i++) {
            var cmp = a[i].CompareTo(b[i]);
            if (cmp != 0) {
                return cmp;
            }
        }
        return a.Length.CompareTo(b.Length);
    }

    private static int Rank(object value) => value switch {
        long or double => 1,
        bool => 2,
        string => 3,
        byte[] => 4,
        _ => throw new YamlbaothException(
            $"unsupported data-tree value type '{value.GetType().Name}'"),
    };
}
