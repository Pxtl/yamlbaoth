using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;
using Yamlbaoth.YbRaw;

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
        foreach (var layer in YbRawPipeline.SortLayers(ybind.Layers)) {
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
        var parentRaw = ctx.ReadRows(table);
        var parentRows = parentRaw.Rows;
        var childExports = new List<(
            YbindChild Child,
            IReadOnlyList<IReadOnlyList<YbdsRow>> RowsPerParent)>();
        foreach (var child in table.Children) {
            childExports.Add((child, ExportChildRows(ctx, table, child, parentRows)));
        }
        var rows = new List<YbdsRow>();
        for (var i = 0; i < parentRows.Count; i++) {
            var childRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
            foreach (var (child, rowsPerParent) in childExports) {
                childRows[child.Key] = rowsPerParent[i];
            }
            rows.Add(new YbdsRow(
                ToFieldKeyed(table.Fields, parentRows[i]),
                childRows));
        }
        Directory.CreateDirectory(dataRoot);
        DataTreeWriter.WriteDatasetFile(
            Path.Combine(dataRoot, table.Name! + DataTreeReader.FileExtension),
            table,
            rows);
    }

    private static IReadOnlyList<IReadOnlyList<YbdsRow>> ExportChildRows(
        ExportContext ctx,
        YbindTable table,
        YbindChild child,
        IReadOnlyList<YbdsRow> parentRows) {
        var groups = ctx.ChildGroups(child);
        var groupOrder = groups.Keys.ToList();

        var parentKeys = parentRows
            .Select(row => new PkKey(
                child.From.Select(c => row[c])))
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

        var nestedGroups = new Dictionary<PkKey, IReadOnlyList<YbdsRow>>();
        foreach (var key in groupOrder) {
            nestedGroups[key] = groups[key]
                .Select(row => BuildNestedRow(ctx, child, row))
                .ToList();
        }
        var result = new List<IReadOnlyList<YbdsRow>>();
        foreach (var key in parentKeys) {
            IReadOnlyList<YbdsRow> group;
            if (!nestedGroups.TryGetValue(key, out group)) {
                group = new List<YbdsRow>();
            }
            result.Add(group);
        }
        return result;
    }

    /// <summary>
    /// Builds the nested <see cref="YbdsRow"/> for one database row of
    /// <paramref name="table"/>, attaching its children recursively.
    /// </summary>
    private static YbdsRow BuildNestedRow(
        ExportContext ctx,
        YbindTable table,
        YbdsRow row) {
        var childRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
        foreach (var child in table.Children) {
            childRows[child.Key] = ChildRowsForParent(ctx, table, child, row);
        }
        return new YbdsRow(ToFieldKeyed(table.Fields, row), childRows);
    }

    /// <summary>
    /// The nested <see cref="YbdsRow"/>s of the children of
    /// <paramref name="parentRow"/> (a row of <paramref name="parentTable"/>),
    /// matched by the child's relation columns.
    /// </summary>
    private static IReadOnlyList<YbdsRow> ChildRowsForParent(
        ExportContext ctx,
        YbindTable parentTable,
        YbindChild child,
        YbdsRow parentRow) {
        var groups = ctx.ChildGroups(child);
        var parentKey = new PkKey(child.From.Select(
            c => parentRow[c]));
        List<YbdsRow> group;
        if (!groups.TryGetValue(parentKey, out group)) {
            group = new List<YbdsRow>();
        }
        return group
            .Select(row => BuildNestedRow(ctx, child, row))
            .ToList();
    }

    private static YbRawTable ReadRowsFromDb(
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
        var rawRows = dbRows
            .Select(dbRow => new YbdsRow(
                fields.ToDictionary(
                    f => f.Column!, f => dbRow[f.Column!]),
                new Dictionary<string, IReadOnlyList<YbdsRow>>()))
            .ToList();
        foreach (var rawRow in rawRows) {
            ConstraintValidator.ValidateRow(
                table.Table!, fields, ToFieldKeyed(fields, rawRow));
        }
        return new YbRawTable(table, rawRows);
    }

    /// <summary>
    /// Converts a raw (column-name-keyed) row to a data-tree
    /// (field-name-keyed) row, mapping each declared column to its field name.
    /// Columns with no declared field (auto-columns) keep their column name as
    /// the field name.
    /// </summary>
    private static Dictionary<string, object?> ToFieldKeyed(
        IEnumerable<YbindField> fields,
        YbdsRow rawRow) {
        var fieldByColumn = fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column!);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kvp in rawRow.Values) {
            if (fieldByColumn.TryGetValue(kvp.Key, out var field)) {
                result[field.Name!] = kvp.Value;
            } else {
                result[kvp.Key] = kvp.Value;
            }
        }
        return result;
    }

    /// <summary>
    /// Caches shared across one export so each database table is read once
    /// and each child table's rows are grouped once.
    /// </summary>
    private sealed class ExportContext {
        private readonly IDatabase _db;
        private readonly Dictionary<string, YbRawTable> _rowCache
            = new();
        private readonly Dictionary<string,
            Dictionary<PkKey, List<YbdsRow>>> _groupCache
            = new();

        public ExportContext(IDatabase db) {
            _db = db;
        }

        public YbRawTable ReadRows(YbindTable table) {
            if (_rowCache.TryGetValue(table.Table!, out var raw)) {
                return raw;
            }
            raw = ReadRowsFromDb(_db, table);
            _rowCache[table.Table!] = raw;
            return raw;
        }

        public Dictionary<PkKey, List<YbdsRow>> ChildGroups(
            YbindChild child) {
            if (_groupCache.TryGetValue(child.Table!, out var groups)) {
                return groups;
            }
            var childRaw = ReadRows(child);
            groups = new Dictionary<PkKey, List<YbdsRow>>();
            foreach (var row in childRaw.Rows) {
                var key = new PkKey(child.To.Select(
                    c => row[c]));
                if (groups.TryGetValue(key, out var group)) {
                    group.Add(row);
                } else {
                    groups[key] = new List<YbdsRow> { row };
                }
            }
            _groupCache[child.Table!] = groups;
            return groups;
        }
    }

}
