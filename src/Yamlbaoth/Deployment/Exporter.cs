using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Exports the database's tables to the data tree: each table's rows are
/// written to its data-tree file, sorted by the table's primary key.
/// </summary>
public static class Exporter {
    /// <summary>
    /// Exports the tables of the given <paramref name="ybind"/>'s database to
    /// the data tree.
    /// </summary>
    /// <param name="ybind">The resolved ybind to export.</param>
    public static void Export(
        Ybind ybind) {
        using var db = SqliteConnectionFactory.Instance.Connect(
            ybind.Database.ConnectionString);
        foreach (var table in ybind.Layers[0].Tables) {
            if (!db.TableExists(table.Table)) {
                throw new YamlbaothException(
                    $"table '{table.Table}' was not found in the database");
            }
            var fields = table.Fields.Where(f => !f.DoIgnore).ToList();
            var dbColumns = new HashSet<string>(
                db.GetColumns(table.Table),
                StringComparer.Ordinal);
            foreach (var field in fields) {
                if (!dbColumns.Contains(field.Column)) {
                    throw new YamlbaothException(
                        $"column '{field.Column}' of table '{table.Table}' "
                        + "was not found in the database");
                }
            }
            var dbRows = db.ReadTable(
                table.Table,
                fields.Select(f => f.Column).ToList(),
                table.PrimaryKeyFields.Select(f => f.Column).ToList());
            var rows = dbRows
                .Select(dbRow => new DataTreeRow(
                    fields.ToDictionary(
                        f => f.Name,
                        f => dbRow[f.Column])))
                .ToList();
            DataTreeWriter.WriteDatasetFile(
                Path.Combine(
                    ybind.DataTreeDirectoryPath,
                    table.Name + DataTreeReader.FileExtension),
                table,
                rows);
        }
    }
}
