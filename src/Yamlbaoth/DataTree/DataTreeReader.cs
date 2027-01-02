using System.Globalization;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.DataTree;

/// <summary>
/// Reads dataset files (".ybds.yaml"). A table's dataset is a YAML list of
/// rows; rows are returned sorted by the table's primary key.
/// </summary>
public static class DataTreeReader {
    /// <summary>
    /// The file extension for a table's dataset (the "ds" in ".ybds.yaml").
    /// </summary>
    public const string FileExtension = ".ybds.yaml";

    /// <summary>
    /// Reads the dataset at <paramref name="path"/> for <paramref name="table"/>.
    /// The file must exist; an empty file is an empty table.
    /// </summary>
    public static IReadOnlyList<YbdsRow> ReadDatasetFile(
        string path,
        YbindTable table
    ) {
        if (!File.Exists(path)) {
            throw new YamlbaothException(
                $"no dataset file for table '{table.Name}' at '{path}'"
            );
        }
        string text;
        using (var fileReader = new StreamReader(path)) {
            text = fileReader.ReadToEnd();
        }
        YamlStream stream = new();
        using var textReader = new StringReader(text);
        stream.Load(textReader);
        var root = stream.Documents.Count == 0 ? null : stream.Documents[0].RootNode;
        if (root is null
            || (root is YamlScalarNode emptyScalar && emptyScalar.Value == "")) {
            return Array.Empty<YbdsRow>();
        }
        if (!(root is YamlSequenceNode seq)) {
            throw Fail(
                root,
                $"dataset file for table '{table.Name}' must be a list of rows"
            );
        }

        var rows = new List<YbdsRow>();
        foreach (var child in seq.Children) {
            rows.Add(ParseRow(child, table, parent: null));
        }
        SortRows(rows, table);
        ValidateUniqueKeys(
            rows,
            table,
            table.PrimaryKeyFields.Select(f => f.Name!).ToList()
        );
        return rows;
    }

    /// <summary>
    /// Parses one row of <paramref name="table"/> (any depth in the data tree).
    /// The row's nested children are parsed recursively, so the data tree is
    /// n-level. When <paramref name="parent"/> is set, the child's relation
    /// columns (its <see cref="YbindChild.To"/> columns) are implied from the
    /// parent row and are not read from the file.
    /// </summary>
    private static YbdsRow ParseRow(
        YamlNode node,
        YbindTable table,
        YbindTable? parent
    ) {
        var impliedFieldNames = ImpliedFieldNames(table, parent);
        var context = parent is null
            ? $"a row of table '{table.Name}'"
            : $"a row of child '{((YbindChild)table).Key}' of table '{parent!.Name}'";
        if (!(node is YamlMappingNode rowNode)) {
            throw Fail(node, $"{context} must be a mapping of fields");
        }
        var childFields = table.Fields
            .Where(f => !f.DoIgnore && !impliedFieldNames.Contains(f.Name!))
            .ToList();
        var childByKey = table.Children.ToDictionary(c => c.Key!);
        var knownFieldNames = new HashSet<string>(
            childFields.Select(f => f.Name!)
        );
        foreach (var key in childByKey.Keys) {
            knownFieldNames.Add(key);
        }
        var ignoredFieldNames = new HashSet<string>(
            table.Fields.Where(f => f.DoIgnore).Select(f => f.Name!));
        var values = new Dictionary<string, object?>();
        var childNodes = new List<(string Key, YamlNode Node)>();
        foreach (var entry in rowNode.Children) {
            var keyNode = entry.Key;
            var key = keyNode is YamlScalarNode keyScalar && keyScalar.Value is not null
                ? keyScalar.Value
                : throw Fail(keyNode, $"expected a field name in {context}");
            if (impliedFieldNames.Contains(key)) {
                throw Fail(
                    keyNode,
                    $"{context}: column '{key}' is implied from the parent row and "
                    + "must not be declared"
                );
            }
            if (childByKey.TryGetValue(key, out var child)) {
                childNodes.Add((key, entry.Value));
            } else if (knownFieldNames.Contains(key)) {
                values[key] = ParseValue(entry.Value, key, table);
            } else if (!table.DoAutoColumns) {
                throw Fail(keyNode, $"unknown field '{key}' in {context}");
            } else if (ignoredFieldNames.Contains(key)) {
                throw Fail(
                    keyNode,
                    $"ignored field '{key}' is present in {context}"
                );
            } else {
                values[key] = ParseValue(entry.Value, key, table);
            }
        }
        var pkNames = table.PrimaryKeyFields
            .Where(f => !impliedFieldNames.Contains(f.Name!))
            .Select(f => f.Name!)
            .ToList();
        foreach (var name in pkNames) {
            if (!values.ContainsKey(name) || values[name] is null) {
                throw Fail(
                    rowNode,
                    $"{context} is missing its primary key column '{name}'"
                );
            }
        }
        var childRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
        foreach (var (key, childNode) in childNodes) {
            childRows[key] = ParseChildRows(childNode, childByKey[key], table, values);
        }
        return new YbdsRow(values, childRows);
    }

    /// <summary>
    /// Parses the children of a parent row, validating the relation columns
    /// and sorting the rows by the child's primary key (excluding the implied
    /// relation columns).
    /// </summary>
    private static IReadOnlyList<YbdsRow> ParseChildRows(
        YamlNode node,
        YbindChild child,
        YbindTable parent,
        IReadOnlyDictionary<string, object?> parentValues
    ) {
        var context = $"child '{child.Key}' of table '{parent.Name}'";
        if (!(node is YamlSequenceNode seq)) {
            throw Fail(node, $"expected '{context}' to be a list of rows");
        }
        foreach (var column in child.From) {
            var field = parent.Fields.First(f => f.Column == column);
            var value = parentValues.TryGetValue(field.Name!, out var v) ? v : null;
            if (value is null) {
                throw Fail(
                    seq,
                    $"a row of table '{parent.Name}' declares {child.Key} children but "
                    + $"'{field.Name}' (its '{child.Key}' relation column) is null"
                );
            }
        }
        var impliedFieldNames = ImpliedFieldNames(child, parent);
        var rows = new List<YbdsRow>();
        foreach (var entry in seq.Children) {
            rows.Add(ParseRow(entry, child, parent));
        }
        var pkNames = child.PrimaryKeyFields
            .Where(f => !impliedFieldNames.Contains(f.Name!))
            .Select(f => f.Name!)
            .ToList();
        rows.Sort((a, b) =>
            RowValueComparer.CompareRows(a, b, pkNames));
        ValidateChildUniqueKeys(rows, child, parent, pkNames);
        return rows;
    }

    /// <summary>
    /// The field names of the child's relation columns (its
    /// <see cref="YbindChild.To"/> columns), which are implied from the parent
    /// row and absent from the child rows in the data tree.
    /// </summary>
    private static HashSet<string> ImpliedFieldNames(
        YbindTable table,
        YbindTable? parent
    ) {
        if (parent is null) {
            return new HashSet<string>();
        }
        var to = ((YbindChild)table).To;
        var names = table.Fields
            .Where(f => to.Contains(f.Column!))
            .Select(f => f.Name!)
            .ToList();
        return new HashSet<string>(names);
    }

    /// <summary>
    /// Parses a data-tree value: a scalar, or a mapping (a composite row-name
    /// for a foreign-key field, whose keys are the target row-name fields).
    /// </summary>
    private static object? ParseValue(
        YamlNode node,
        string fieldName,
        YbindTable table
    ) {
        if (node is YamlMappingNode mapping) {
            return ParseMapping(mapping, fieldName, table);
        }
        return ParseScalar(node, fieldName, table);
    }

    /// <summary>
    /// Parses a composite row-name mapping (a mapping of the is-row-name
    /// field names to their values) into a <see cref="Dictionary{TKey,
    /// TValue}"/>.
    /// </summary>
    private static Dictionary<string, object?> ParseMapping(
        YamlMappingNode mapping,
        string fieldName,
        YbindTable table
    ) {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var entry in mapping.Children) {
            if (!(entry.Key is YamlScalarNode keyScalar)) {
                throw Fail(
                    entry.Key,
                    $"expected a field name in row-name mapping '{fieldName}'"
                );
            }
            result[keyScalar.Value!] = ParseValue(
                entry.Value, keyScalar.Value!, table);
        }
        return result;
    }

    /// <summary>
    /// Classifies a scalar node into a data-tree value.
    /// </summary>
    /// <remarks>
    /// YamlDotNet's representation model (the <c>YamlStream</c> we load) leaves
    /// plain-scalar tags unresolved, so value types are classified here from the
    /// scalar's style and text, per the YAML spec: quoted scalars are strings;
    /// plain scalars are tested, in order, for null, boolean, integer, and
    /// float; anything else (including timestamps) is carried as its raw text.
    /// The built-in object-model serializer is not used because it would not
    /// preserve unknown scalars as raw text, nor give the per-field,
    /// line-numbered errors this reader needs.
    /// </remarks>
    private static object? ParseScalar(
        YamlNode node,
        string fieldName,
        YbindTable table
    ) {
        if (!(node is YamlScalarNode scalar)) {
            throw Fail(
                node,
                $"field '{fieldName}' of table '{table.Name}' must be a scalar value, "
                + "not a list or mapping"
            );
        }
        if (scalar.Style is ScalarStyle.SingleQuoted or ScalarStyle.DoubleQuoted) {
            return scalar.Value;
        }
        var value = scalar.Value;
        if (value is null or "" or "~" or "null" or "Null" or "NULL") {
            return null;
        }
        if (IsBoolValue(value)) {
            return ParseBool(scalar);
        }
        if (ParseInt(scalar) is { } intValue) {
            return intValue;
        }
        if (ParseFloat(scalar) is { } floatValue) {
            return floatValue;
        }
        // Anything else (including timestamps) is carried as its raw text.
        return value;
    }

    private static bool IsBoolValue(string value)
        => value is "y" or "Y" or "yes" or "Yes" or "YES"
            or "n" or "N" or "no" or "No" or "NO"
            or "true" or "True" or "TRUE"
            or "false" or "False" or "FALSE"
            or "on" or "On" or "ON"
            or "off" or "Off" or "OFF";

    private static long? ParseInt(YamlScalarNode node) {
        var value = node.Value ?? "";
        if (long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var plain)) {
            return plain;
        }
        var isNegative = value.StartsWith("-", StringComparison.Ordinal);
        var body = isNegative ? value.Substring(1) : value;
        int? radix = null;
        if (body.StartsWith("0x", StringComparison.Ordinal)) {
            radix = 16;
        } else if (body.StartsWith("0o", StringComparison.Ordinal)) {
            radix = 8;
        } else if (body.StartsWith("0b", StringComparison.Ordinal)) {
            radix = 2;
        }
        if (radix is null || body.Length <= 2) {
            return null;
        }
        try {
            var magnitude = Convert.ToInt64(body.Substring(2), radix.Value);
            return isNegative ? -magnitude : magnitude;
        } catch (FormatException) {
            return null;
        }
    }

    private static double? ParseFloat(YamlScalarNode node) {
        var value = node.Value ?? "";
        if (value is ".inf" or "+.inf") {
            return double.PositiveInfinity;
        }
        if (value is "-.inf") {
            return double.NegativeInfinity;
        }
        if (value is ".nan") {
            return double.NaN;
        }
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture,
            out var parsed)) {
            return parsed;
        }
        return null;
    }

    private static bool ParseBool(YamlScalarNode node) {
        var value = node.Value?.Trim().ToLowerInvariant();
        return value is "y" or "yes" or "true" or "on";
    }

    /// <summary>
    /// Sorts <paramref name="rows"/> in place by the table's primary key
    /// columns, ascending.
    /// </summary>
    public static void SortRows(List<YbdsRow> rows, YbindTable table) {
        var pkNames = table.PrimaryKeyFields.Select(f => f.Name!).ToList();
        rows.Sort((a, b) =>
            RowValueComparer.CompareRows(a, b, pkNames));
    }

    private static void ValidateUniqueKeys(
        IReadOnlyList<YbdsRow> rows,
        YbindTable table,
        IReadOnlyList<string> pkNames
    ) {
        for (var i = 1; i < rows.Count; i++) {
            var a = rows[i - 1];
            var b = rows[i];
            var duplicate = true;
            foreach (var name in pkNames) {
                if (!RowValueComparer.ValuesEqual(a[name], b[name])) {
                    duplicate = false;
                    break;
                }
            }
            if (duplicate) {
                var keys = string.Join(
                    ", ",
                    pkNames.Select(n => $"{n}: {b[n]}")
                );
                throw new YamlbaothException(
                    $"table '{table.Name}' declares the same primary key ({keys}) "
                    + "more than once in its dataset file"
                );
            }
        }
    }

    private static void ValidateChildUniqueKeys(
        IReadOnlyList<YbdsRow> rows,
        YbindChild child,
        YbindTable parent,
        IReadOnlyList<string> pkNames
    ) {
        for (var i = 1; i < rows.Count; i++) {
            var a = rows[i - 1];
            var b = rows[i];
            var duplicate = true;
            foreach (var name in pkNames) {
                if (!RowValueComparer.ValuesEqual(a[name], b[name])) {
                    duplicate = false;
                    break;
                }
            }
            if (duplicate) {
                throw new YamlbaothException(
                    $"child '{child.Key}' of table '{parent.Name}' declares the same "
                    + "primary key more than once under one row"
                );
            }
        }
    }

    // MARK: - node helpers

    private static YamlbaothException Fail(YamlNode node, string message)
        => new($"dataset line {node.Start.Line + 1}: {message}");
}
