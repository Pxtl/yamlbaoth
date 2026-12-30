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
        using var db = DatabaseFactory.Create(
            ybind.Database!);
        var ctx = new ExportContext(db);
        foreach (var layer in TopologicalOrder(ybind.Layers)) {
            var layerPath = layer.IsDirectory
                ? Path.Combine(
                    ybind.DataTreeDirectoryPath,
                    layer.Name!)
                : ybind.DataTreeDirectoryPath!;
            foreach (var table in layer.Tables) {
                ExportTable(ctx, layerPath, table);
            }
        }
    }

    private static void ExportTable(
        ExportContext ctx,
        string dataRoot,
        YbindTable table) {
        var parentRows = ctx.ReadRows(table);
        var childExports = new List<(
            YbindChild Child,
            IReadOnlyList<IReadOnlyList<TableRow>> RowsPerParent)>();
        foreach (var child in table.Children) {
            childExports.Add((child, ExportChildRows(ctx, table, child, parentRows)));
        }
        var rows = new List<TableRow>();
        for (var i = 0; i < parentRows.Count; i++) {
            var childRows = new Dictionary<string, IReadOnlyList<TableRow>>();
            foreach (var (child, rowsPerParent) in childExports) {
                childRows[child.Key] = rowsPerParent[i];
            }
            rows.Add(new TableRow(
                new Dictionary<string, object?>(parentRows[i]),
                childRows));
        }
        Directory.CreateDirectory(dataRoot);
        DataTreeWriter.WriteDatasetFile(
            Path.Combine(dataRoot, table.Name! + DataTreeReader.FileExtension),
            table,
            rows);
    }

    private static IReadOnlyList<IReadOnlyList<TableRow>> ExportChildRows(
        ExportContext ctx,
        YbindTable table,
        YbindChild child,
        IReadOnlyList<Dictionary<string, object?>> parentRows) {
        var groups = ctx.ChildGroups(child);
        var groupOrder = groups.Keys.ToList();
        var parentFieldByColumn = table.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);

        var parentKeys = parentRows
            .Select(row => new PkKey(
                child.From.Select(
                    c => row[parentFieldByColumn[c].Name!])))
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
                throw new YamlbaothException(
                    $"database contains rows of child table '{child.Table}' "
                    + "with no matching row of parent table "
                    + $"'{table.Table}' on the relation columns "
                    + $"({string.Join(", ", child.To)})");
            }
            if (count > 1) {
                throw new YamlbaothException(
                    $"rows of child table '{child.Table}' match more than one "
                    + $"row of parent table '{table.Table}' on the relation columns "
                    + $"({string.Join(", ", child.From)}); the relation must match "
                    + "at most one parent row");
            }
        }

        var nestedGroups = new Dictionary<PkKey, IReadOnlyList<TableRow>>();
        foreach (var key in groupOrder) {
            nestedGroups[key] = groups[key]
                .Select(row => BuildNestedRow(ctx, child, row))
                .ToList();
        }
        var result = new List<IReadOnlyList<TableRow>>();
        foreach (var key in parentKeys) {
            IReadOnlyList<TableRow> group;
            if (!nestedGroups.TryGetValue(key, out group)) {
                group = new List<TableRow>();
            }
            result.Add(group);
        }
        return result;
    }

    /// <summary>
    /// Builds the nested <see cref="TableRow"/> for one database row of
    /// <paramref name="table"/>, attaching its children recursively.
    /// </summary>
    private static TableRow BuildNestedRow(
        ExportContext ctx,
        YbindTable table,
        Dictionary<string, object?> row) {
        var childRows = new Dictionary<string, IReadOnlyList<TableRow>>();
        foreach (var child in table.Children) {
            childRows[child.Key] = ChildRowsForParent(ctx, table, child, row);
        }
        return new TableRow(row, childRows);
    }

    /// <summary>
    /// The nested <see cref="TableRow"/>s of the children of
    /// <paramref name="parentRow"/> (a row of <paramref name="parentTable"/>),
    /// matched by the child's relation columns.
    /// </summary>
    private static IReadOnlyList<TableRow> ChildRowsForParent(
        ExportContext ctx,
        YbindTable parentTable,
        YbindChild child,
        Dictionary<string, object?> parentRow) {
        var groups = ctx.ChildGroups(child);
        var parentFieldByColumn = parentTable.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var parentKey = new PkKey(child.From.Select(
            c => parentRow[parentFieldByColumn[c].Name!]));
        List<Dictionary<string, object?>> group;
        if (!groups.TryGetValue(parentKey, out group)) {
            group = new List<Dictionary<string, object?>>();
        }
        return group
            .Select(row => BuildNestedRow(ctx, child, row))
            .ToList();
    }

    private static List<Dictionary<string, object?>> ReadRowsFromDb(
        IDatabase db,
        YbindTable table) {
        if (!db.TableExists(table.Table!)) {
            throw new YamlbaothException(
                $"table '{table.Table}' was not found in the database");
        }
        var fields = table.Fields.Where(f => !f.DoIgnore).ToList();
        var dbColumns = new HashSet<string>(
            db.GetColumns(table.Table!),
            StringComparer.Ordinal);
        if (table.DoAutoColumns) {
            var declaredColumns = new HashSet<string>(
                fields.Select(f => f.Column!),
                StringComparer.Ordinal);
            foreach (var column in dbColumns
                .Where(c => !declaredColumns.Contains(c))
                .OrderBy(c => c, StringComparer.Ordinal)) {
                fields.Add(new YbindField {
                    Name = column,
                    Column = column,
                });
            }
        }
        foreach (var field in fields) {
            if (!dbColumns.Contains(field.Column!)) {
                throw new YamlbaothException(
                    $"column '{field.Column}' of table '{table.Table}' "
                    + "was not found in the database");
            }
        }
        var dbRows = db.ReadTable(
            table.Table!,
            fields.Select(f => f.Column!).ToList(),
            table.PrimaryKeyFields.Select(f => f.Column!).ToList());
        var result = dbRows
            .Select(dbRow => fields.ToDictionary(
                f => f.Name!, f => dbRow[f.Column!]))
            .ToList();
        foreach (var row in result) {
            ConstraintValidator.ValidateRow(table.Table!, fields, row);
        }
        return result;
    }

    /// <summary>
    /// Caches shared across one export so each database table is read once
    /// and each child table's rows are grouped once.
    /// </summary>
    private sealed class ExportContext {
        private readonly IDatabase _db;
        private readonly Dictionary<string, List<Dictionary<string, object?>>> _rowCache
            = new();
        private readonly Dictionary<string,
            Dictionary<PkKey, List<Dictionary<string, object?>>>> _groupCache
            = new();

        public ExportContext(IDatabase db) {
            _db = db;
        }

        public List<Dictionary<string, object?>> ReadRows(YbindTable table) {
            if (_rowCache.TryGetValue(table.Table!, out var rows)) {
                return rows;
            }
            rows = ReadRowsFromDb(_db, table);
            _rowCache[table.Table!] = rows;
            return rows;
        }

        public Dictionary<PkKey, List<Dictionary<string, object?>>> ChildGroups(
            YbindChild child) {
            if (_groupCache.TryGetValue(child.Table!, out var groups)) {
                return groups;
            }
            var childRows = ReadRows(child);
            var childFieldByColumn = child.Fields
                .Where(f => !f.DoIgnore)
                .ToDictionary(f => f.Column);
            groups = new Dictionary<PkKey, List<Dictionary<string, object?>>>();
            foreach (var row in childRows) {
                var key = new PkKey(child.To.Select(
                    c => row[childFieldByColumn[c].Name!]));
                if (groups.TryGetValue(key, out var group)) {
                    group.Add(row);
                } else {
                    groups[key] =
                        new List<Dictionary<string, object?>> { row };
                }
            }
            _groupCache[child.Table!] = groups;
            return groups;
        }
    }

    /// <summary>
    /// Returns the layers in topological order based on their depends-on
    /// dependencies.
    /// </summary>
    private static IEnumerable<YbindLayer> TopologicalOrder(
        IList<YbindLayer> layers) {
        var byName = layers
            .ToDictionary(l => l.Name!, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<YbindLayer>(layers.Count);
        foreach (var layer in layers) {
            Visit(layer.Name!, byName, visited, result);
        }
        return result;

        static void Visit(
            string name,
            Dictionary<string, YbindLayer> byName,
            HashSet<string> visited,
            List<YbindLayer> result) {
            if (!visited.Add(name)) {
                return;
            }
            var layer = byName[name];
            foreach (var dep in layer.DependsOn) {
                Visit(dep, byName, visited, result);
            }
            result.Add(layer);
        }
    }
}
