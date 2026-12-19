using YamlBaoth.DataTree;
using YamlBaoth.Database;
using YamlBaoth.Ybind;

namespace YamlBaoth.Deployment;

/// <summary>
/// Exports the database's tables to the data tree: each table's rows are
/// written to its data-tree file, sorted by the table's primary key, with
/// each child table's rows nested under their parent row.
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
            ExportTable(db, context.DataRoot, table);
        }
    }

    private static void ExportTable(
        SqliteDatabase db,
        string dataRoot,
        YbindTable table) {
        var parentRows = ReadRows(db, table);
        var children = new List<List<ChildRows>>();
        foreach (var child in table.Children) {
            children.Add(ExportChildRows(db, table, child, parentRows));
        }
        var rows = new List<TableRow>();
        for (var i = 0; i < parentRows.Count; i++) {
            var perChild = children.Select(list => list[i]).ToList();
            rows.Add(new TableRow(parentRows[i], perChild));
        }
        DataTreeWriter.WriteTableFile(
            Path.Combine(dataRoot, table.Name + DataTreeReader.FileExtension),
            table,
            rows);
    }

    private static List<ChildRows> ExportChildRows(
        SqliteDatabase db,
        YbindTable table,
        YbindChild child,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> parentRows) {
        var childTable = child.Table;
        var childRows = ReadRows(db, childTable);
        var childFieldByColumn = childTable.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var parentFieldByColumn = table.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);

        var groups = new Dictionary<PkKey, List<IReadOnlyDictionary<string, object?>>>();
        var groupOrder = new List<PkKey>();
        foreach (var row in childRows) {
            var key = new PkKey(child.To.Select(c => row[childFieldByColumn[c].Name]));
            if (groups.TryGetValue(key, out var group)) {
                group.Add(row);
            } else {
                groups[key] = group =
                    new List<IReadOnlyDictionary<string, object?>> { row };
                groupOrder.Add(key);
            }
        }

        var parentKeys = parentRows
            .Select(row => new PkKey(
                child.From.Select(c => row[parentFieldByColumn[c].Name])))
            .ToList();
        var parentCounts = new Dictionary<PkKey, int>();
        foreach (var key in parentKeys) {
            int count;
            if (!parentCounts.TryGetValue(key, out count)) {
                count = 0;
            }
            parentCounts[key] = count + 1;
        }
        foreach (var key in groupOrder) {
            int count;
            if (!parentCounts.TryGetValue(key, out count)) {
                count = 0;
            }
            if (count == 0) {
                throw new YamlBaothException(
                    $"database contains rows of child table '{childTable.Table}' "
                    + "with no matching row of parent table "
                    + $"'{table.Table}' on the relation columns "
                    + $"({string.Join(", ", child.To)})");
            }
            if (count > 1) {
                throw new YamlBaothException(
                    $"rows of child table '{childTable.Table}' match more than one "
                    + $"row of parent table '{table.Table}' on the relation columns "
                    + $"({string.Join(", ", child.From)}); the relation must match "
                    + "at most one parent row");
            }
        }

        var result = new List<ChildRows>();
        foreach (var key in parentKeys) {
            List<IReadOnlyDictionary<string, object?>> group;
            if (!groups.TryGetValue(key, out group)) {
                group = new List<IReadOnlyDictionary<string, object?>>();
            }
            result.Add(
                new ChildRows(
                    child,
                    group.Select(row => new DataRow(row)).ToList()));
        }
        return result;
    }

    private static List<Dictionary<string, object?>> ReadRows(
        SqliteDatabase db,
        YbindTable table) {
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
        var dbRows = db.ReadTable(
            table.Table,
            fields.Select(f => f.Column).ToList(),
            table.PrimaryKeyFields.Select(f => f.Column).ToList());
        return dbRows
            .Select(dbRow => fields.ToDictionary(f => f.Name, f => dbRow[f.Column]))
            .ToList();
    }
}
