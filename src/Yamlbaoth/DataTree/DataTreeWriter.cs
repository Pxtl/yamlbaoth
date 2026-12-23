using System.Globalization;
using System.Text;
using YamlDotNet;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.DataTree;

/// <summary>
/// Writes data-tree files (".ybds.yaml"). Rows are written in the order given;
/// callers must pass them sorted by primary key.
/// </summary>
public static class DataTreeWriter {
    /// <summary>
    /// Writes <paramref name="rows"/> to the data-tree file at <paramref name="path"/>,
    /// one row mapping per line-group, fields in the table's declared order.
    /// </summary>
    public static void WriteTableFile(
        string path,
        YbindTable table,
        IReadOnlyList<DataRow> rows) {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        Directory.CreateDirectory(directory);

        var seq = new YamlSequenceNode();
        foreach (var row in rows) {
            var map = new YamlMappingNode();
            foreach (var field in table.Fields.Where(f => !f.DoIgnore)) {
                map.Children.Add(
                    new YamlScalarNode(field.Name),
                    ValueNode(row[field.Name], field, table));
            }
            seq.Children.Add(map);
        }
        var stream = new YamlStream(new YamlDocument(seq));
        using var writer = new StreamWriter(path, false, new UTF8Encoding(false));
        stream.Save(writer);
    }

    private static YamlScalarNode ValueNode(
        object? value,
        YbindField field,
        YbindTable table) {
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
                    $"blob column '{field.Column}' of table '{table.Name}' cannot be "
                    + "written to the data tree yet");
            default:
                throw new YamlbaothException(
                    $"unsupported value type '{value.GetType().Name}' for field "
                    + $"'{field.Name}' of table '{table.Name}'");
        }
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
