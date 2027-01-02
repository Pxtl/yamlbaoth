using System.Globalization;
using System.Text;
using YamlDotNet;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.DataTree;

/// <summary>
/// Writes dataset files (".ybds.yaml"). Rows are written in the order given;
/// callers must pass them sorted by primary key.
/// </summary>
public static class DataTreeWriter {
    /// <summary>
    /// Writes <paramref name="rows"/> to the dataset file at <paramref name="path"/>,
    /// one row per line-group, fields in the table's declared order.
    /// </summary>
    public static void WriteDatasetFile(
        string path,
        YbindTable table,
        IReadOnlyList<YbdsRow> rows
    ) {
        var dirPath = Path.GetDirectoryName(Path.GetFullPath(path));
        Directory.CreateDirectory(dirPath);

        var seq = new YamlSequenceNode();
        foreach (var row in rows) {
            seq.Children.Add(RenderRow(row, table, new HashSet<string>()));
        }
        var stream = new YamlStream(new YamlDocument(seq));
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        stream.Save(writer);
    }

    /// <summary>
    /// Renders one row of the data tree at any depth: the row's own fields,
    /// then its nested child rows as a YAML sequence, each rendered
    /// recursively. The relation columns (a child's <see cref="YbindChild.To"/>
    /// columns) are implied from the parent row, so they are omitted from the
    /// child rows.
    /// </summary>
    private static YamlMappingNode RenderRow(
        YbdsRow row,
        YbindTable table,
        HashSet<string> impliedFieldNames
    ) {
        var map = new YamlMappingNode();
        var declaredNames = new HashSet<string>(
            table.Fields.Where(f => !f.DoIgnore).Select(f => f.Name!));
        // A declared field absent from the row's values is a foreign-key
        // reference column (omitted by foreign-key resolution) and is not
        // rendered.
        foreach (var field in table.Fields
            .Where(f => !f.DoIgnore
                && !impliedFieldNames.Contains(f.Name!)
                && row.Values.ContainsKey(f.Name!))) {
            // Field names are plain scalars; values are quoted in ValueNode.
            map.Children.Add(
                new YamlScalarNode(field.Name!),
                ValueNode(row.Values[field.Name!], field.Name!, field.Column!, table)
            );
        }
        foreach (var key in row.Values.Keys.OrderBy(k => k, StringComparer.Ordinal)) {
            if (impliedFieldNames.Contains(key) || declaredNames.Contains(key)) {
                continue;
            }
            map.Children.Add(
                new YamlScalarNode(key),
                ValueNode(row.Values[key], key, key, table)
            );
        }
        foreach (var child in table.Children) {
            if (!row.ChildRows.TryGetValue(child.Key, out var childRows)
                || childRows.Count == 0) {
                continue;
            }
            var implied = ImpliedFieldNames(child);
            var childSeq = new YamlSequenceNode();
            foreach (var childRow in childRows) {
                childSeq.Children.Add(RenderRow(childRow, child, implied));
            }
            map.Children.Add(new YamlScalarNode(child.Key), childSeq);
        }
        return map;
    }

    /// <summary>
    /// The field names of <paramref name="child"/'s relation columns (its
    /// <see cref="YbindChild.To"/> columns), which are implied from the parent
    /// row and omitted from the child rows.
    /// </summary>
    private static HashSet<string> ImpliedFieldNames(YbindChild child) {
        var names = child.Fields
            .Where(f => child.To.Contains(f.Column!))
            .Select(f => f.Name!)
            .ToList();
        return new HashSet<string>(names);
    }

    /// <summary>
    /// Renders a data-tree value as a YAML node. Scalars are rendered as YAML
    /// scalars (strings single-quoted so a value like "on" round-trips as the
    /// string "on" rather than the boolean true); a composite row-name (a
    /// mapping of the is-row-name field names to their values) is rendered as
    /// a nested mapping.
    /// </summary>
    private static YamlNode ValueNode(
        object? value,
        string name,
        string column,
        YbindTable table
    ) {
        switch (value) {
            case null:
                return new YamlScalarNode("null");
            case long l:
                return new YamlScalarNode(l.ToString(CultureInfo.InvariantCulture));
            case double d:
                return new YamlScalarNode(DoubleString(d));
            case bool b:
                return new YamlScalarNode(b ? "true" : "false");
            case string s:
                return new YamlScalarNode(s) { Style = ScalarStyle.SingleQuoted };
            case byte[]:
                throw new YamlbaothException(
                    $"blob column '{column}' of table '{table.Name}' cannot be "
                    + "written to the data tree yet"
                );
            case Dictionary<string, object?> mapping:
                return MappingNode(mapping, name, column, table);
            default:
                throw new YamlbaothException(
                    $"unsupported value type '{value.GetType().Name}' for field "
                    + $"'{name}' of table '{table.Name}'"
                );
        }
    }

    /// <summary>
    /// Renders a composite row-name (a mapping of the is-row-name field names
    /// to their values) as a nested YAML mapping.
    /// </summary>
    private static YamlMappingNode MappingNode(
        Dictionary<string, object?> mapping,
        string name,
        string column,
        YbindTable table
    ) {
        var map = new YamlMappingNode();
        foreach (var kvp in mapping) {
            map.Children.Add(
                new YamlScalarNode(kvp.Key),
                ValueNode(kvp.Value, kvp.Key, column, table));
        }
        return map;
    }

    private static string DoubleString(double value) {
        if (double.IsNaN(value)) {
            return ".nan";
        }
        if (double.IsPositiveInfinity(value)) {
            return ".inf";
        }
        if (double.IsNegativeInfinity(value)) {
            return "-.inf";
        }
        return value.ToString("R", CultureInfo.InvariantCulture);
    }
}
