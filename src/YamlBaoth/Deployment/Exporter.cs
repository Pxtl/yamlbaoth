using YamlBaoth.DataTree;
using YamlBaoth.Database;
using YamlBaoth.Ybind;

namespace YamlBaoth.Deployment;

/// <summary>
/// Exports the database's tables to the data tree: each table's rows are
/// written to its data-tree file, sorted by the table's primary key.
/// </summary>
public static class Exporter {
    /// <summary>
    /// Exports the tables declared by the ybind file at
    /// <paramref name="ybindPath"/> to the data tree.
    /// </summary>
    /// <param name="ybindPath">Path to the ybind file.</param>
    /// <param name="connectionStringOverride">
    /// Overrides the ybind's default connection string when given.
    /// </param>
    public static void Export(
        string ybindPath,
        string? connectionStringOverride = null) {
        var context = YbindContext.Load(ybindPath, connectionStringOverride);
        using var db = new SqliteDatabase(context.ConnectionString);
        foreach (var table in context.Ybind.Layers[0].Tables) {
            if (!db.TableExists(table.Table)) {
                throw new YamlBaothException(
                    $"table '{table.Table}' was not found in the database");
            }
            var fields = table.Fields.Where(f => !f.DoIgnore).ToList();
            var dbColumns = new HashSet<string>(
                db.GetColumns(table.Table),
                StringComparer.Ordinal);
            foreach (var field in fields) {
                if (!dbColumns.Contains(field.Column)) {
                    throw new YamlBaothException(
                        $"column '{field.Column}' of table '{table.Table}' "
                        + "was not found in the database");
                }
            }
            if (table.DoAutoColumns) {
                var declaredColumns = new HashSet<string>(
                    fields.Select(f => f.Column),
                    StringComparer.Ordinal);
                foreach (var column in dbColumns
                    .Where(c => !declaredColumns.Contains(c))
                    .OrderBy(c => c, StringComparer.Ordinal)) {
                    fields.Add(new YbindField(column, column, false, false));
                }
            }
            var dbRows = db.ReadTable(
                table.Table,
                fields.Select(f => f.Column).ToList(),
                table.PrimaryKeyFields.Select(f => f.Column).ToList());
            var rows = dbRows
                .Select(dbRow => new DataRow(
                    fields.ToDictionary(
                        f => f.Name,
                        f => dbRow[f.Column])))
                .ToList();
            DataTreeWriter.WriteTableFile(
                Path.Combine(context.DataRoot, table.Name + DataTreeReader.FileExtension),
                table,
                rows);
        }
    }
}
