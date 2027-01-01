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
        var parentRaw = ctx.GetRawTable(table);
        var parentRows = parentRaw.Rows;
        var childExports = new List<(
            YbindChild Child,
            IReadOnlyList<IReadOnlyList<YbdsRow>> DsRowsPerParent)>();
        foreach (var child in table.Children) {
            childExports.Add((child, ExportChildRows(ctx, table, child, parentRows)));
        }
        var dsRows = new List<YbdsRow>();
        for (var i = 0; i < parentRows.Count; i++) {
            var dsChildRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
            foreach (var (child, dsRowsPerParent) in childExports) {
                dsChildRows[child.Key] = dsRowsPerParent[i];
            }
            dsRows.Add(new YbdsRow(
                ToYbdsRowValues(table.Fields, parentRows[i]),
                dsChildRows));
        }
        Directory.CreateDirectory(dataRoot);
        DataTreeWriter.WriteDatasetFile(
            Path.Combine(dataRoot, table.Name! + DataTreeReader.FileExtension),
            table,
            dsRows);
    }

    private static IReadOnlyList<IReadOnlyList<YbdsRow>> ExportChildRows(
        ExportContext ctx,
        YbindTable table,
        YbindChild child,
        IReadOnlyList<YbRawRow> parentRows) {
        var childRawGroups = ctx.GetChildRawGroups(child);
        var childRawGroupOrder = childRawGroups.Keys.ToList();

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
        foreach (var key in childRawGroupOrder) {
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

        var nestedDsRows = new Dictionary<PkKey, IReadOnlyList<YbdsRow>>();
        foreach (var key in childRawGroupOrder) {
            nestedDsRows[key] = childRawGroups[key]
                .Select(row => BuildNestedRow(ctx, child, row))
                .ToList();
        }
        var result = new List<IReadOnlyList<YbdsRow>>();
        foreach (var key in parentKeys) {
            IReadOnlyList<YbdsRow> dsRows;
            if (!nestedDsRows.TryGetValue(key, out dsRows)) {
                dsRows = new List<YbdsRow>();
            }
            result.Add(dsRows);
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
        YbRawRow row) {
        var dsChildRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
        foreach (var child in table.Children) {
            dsChildRows[child.Key] = ChildRowsForParent(ctx, table, child, row);
        }
        return new YbdsRow(ToYbdsRowValues(table.Fields, row), dsChildRows);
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
        YbRawRow parentRow) {
        var childRawGroups = ctx.GetChildRawGroups(child);
        var parentKey = new PkKey(child.From.Select(
            c => parentRow[c]));
        List<YbRawRow> childRawRows;
        if (!childRawGroups.TryGetValue(parentKey, out childRawRows)) {
            childRawRows = new List<YbRawRow>();
        }
        return childRawRows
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
            .Select(dbRow => new YbRawRow(
                fields.ToDictionary(
                    f => f.Column!, f => dbRow[f.Column!])))
            .ToList();
        foreach (var rawRow in rawRows) {
            ConstraintValidator.ValidateRow(
                table.Table!, fields, ToYbdsRowValues(fields, rawRow));
        }
        return new YbRawTable(table, rawRows);
    }

    /// <summary>
    /// Converts a raw (column-name-keyed) row to the field-name-keyed
    /// <see cref="YbdsRow"/> values, mapping each declared column to its field
    /// name. Columns with no declared field (auto-columns) keep their column
    /// name as the field name.
    /// </summary>
    private static Dictionary<string, object?> ToYbdsRowValues(
        IEnumerable<YbindField> fields,
        YbRawRow rawRow) {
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
        private readonly Dictionary<string, YbRawTable> _rawTableCache
            = new();
        private readonly Dictionary<string,
            Dictionary<PkKey, List<YbRawRow>>> _childRawGroups
            = new();

        public ExportContext(IDatabase db) {
            _db = db;
        }

        public YbRawTable GetRawTable(YbindTable table) {
            if (_rawTableCache.TryGetValue(table.Table!, out var rawTable)) {
                return rawTable;
            }
            rawTable = ReadRowsFromDb(_db, table);
            _rawTableCache[table.Table!] = rawTable;
            return rawTable;
        }

        public Dictionary<PkKey, List<YbRawRow>> GetChildRawGroups(
            YbindChild child) {
            if (_childRawGroups.TryGetValue(child.Table!, out var groups)) {
                return groups;
            }
            var childRaw = GetRawTable(child);
            groups = new Dictionary<PkKey, List<YbRawRow>>();
            foreach (var row in childRaw.Rows) {
                var key = new PkKey(child.To.Select(
                    c => row[c]));
                if (groups.TryGetValue(key, out var group)) {
                    group.Add(row);
                } else {
                    groups[key] = new List<YbRawRow> { row };
                }
            }
            _childRawGroups[child.Table!] = groups;
            return groups;
        }
    }

}
