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
        var ctx = new ExportContext(db, ybind);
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
        var fkResolutions = ctx.BuildFkResolutions(table);
        var dsRows = new List<YbdsRow>();
        for (var i = 0; i < parentRows.Count; i++) {
            var dsChildRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
            foreach (var (child, dsRowsPerParent) in childExports) {
                dsChildRows[child.Key] = dsRowsPerParent[i];
            }
            dsRows.Add(new YbdsRow(
                ToYbdsRowValues(table.Fields, parentRows[i], fkResolutions),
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
        var fkResolutions = ctx.BuildFkResolutions(table);
        var dsChildRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
        foreach (var child in table.Children) {
            dsChildRows[child.Key] = ChildRowsForParent(ctx, table, child, row);
        }
        return new YbdsRow(
            ToYbdsRowValues(table.Fields, row, fkResolutions), dsChildRows);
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
        var fields = table.Fields
            .Where(f => !f.DoIgnore)
            // An object-form foreign-key field carries no column of its own
            // (its reference columns are separate declared fields), so it is
            // not read from the database.
            .Where(f => f.ForeignKey?.Relation is null || f.Column is not null)
            .ToList();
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
        YbRawRow rawRow,
        IReadOnlyDictionary<string, FkResolution>? fkResolutions = null) {
        var fieldByColumn = fields
            .Where(f => !f.DoIgnore)
            .Where(f => f.ForeignKey?.Relation is null
                || f.Column is not null)
            .ToDictionary(f => f.Column!);
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kvp in rawRow.Values) {
            if (fieldByColumn.TryGetValue(kvp.Key, out var field)) {
                result[field.Name!] = kvp.Value;
            } else {
                result[kvp.Key] = kvp.Value;
            }
        }
        if (fkResolutions is not null) {
            ResolveFkFields(result, rawRow, fkResolutions);
        }
        return result;
    }

    /// <summary>
    /// Resolves the foreign-key fields of a row: each is replaced by the
    /// target row's row-name (a scalar for a simple row-name, a mapping for a
    /// composite one), and the field's reference columns (its <c>This</c>
    /// columns) are removed from the data-tree values.
    /// </summary>
    private static void ResolveFkFields(
        Dictionary<string, object?> values,
        YbRawRow rawRow,
        IReadOnlyDictionary<string, FkResolution> fkResolutions) {
        foreach (var resolution in fkResolutions) {
            var thisKey = RowName.Key(
                resolution.Value.ThisColumns
                    .Select(c => rawRow[c]).ToList());
            if (!resolution.Value.Lookup.TryGetValue(thisKey,
                out var rowName)) {
                throw new YamlbaothException(
                    $"foreign-key field '{resolution.Key}' references a row "
                    + "that was not found in the target table");
            }
            foreach (var fieldName in resolution.Value.ThisFields) {
                values.Remove(fieldName);
            }
            values[resolution.Key] = rowName.ToValue();
        }
    }

    /// <summary>
    /// The export-time resolution of one foreign-key field: the field's
    /// reference (This) columns and their data-tree field names, plus the
    /// lookup from a This-tuple to the target row's row-name.
    /// </summary>
    private sealed record FkResolution(
        IReadOnlyList<string> ThisColumns,
        IReadOnlyList<string> ThisFields,
        IReadOnlyDictionary<string, RowName> Lookup);

    /// <summary>
    /// Caches shared across one export so each database table is read once
    /// and each child table's rows are grouped once.
    /// </summary>
    private sealed class ExportContext {
        private readonly IDatabase _db;
        private readonly Ybind _ybind;
        private readonly Dictionary<string, YbRawTable> _rawTableCache
            = new();
        private readonly Dictionary<string,
            Dictionary<PkKey, List<YbRawRow>>> _childRawGroups
            = new();
        private readonly Dictionary<string,
            Dictionary<string, FkResolution>> _fkResolutionCache
            = new();

        public ExportContext(IDatabase db, Ybind ybind) {
            _db = db;
            _ybind = ybind;
        }

        public YbindTable ResolveTable(string alias) {
            return _ybind.Layers
                .SelectMany(layer => layer.Tables)
                .Single(table => table.Name == alias);
        }

        public Dictionary<string, FkResolution> BuildFkResolutions(
            YbindTable table) {
            if (_fkResolutionCache.TryGetValue(table.Table!, out var cached)) {
                return cached;
            }
            var resolutions = new Dictionary<string, FkResolution>();
            var fieldByColumn = table.Fields
                .Where(f => !f.DoIgnore)
                .Where(f => f.ForeignKey?.Relation is null
                    || f.Column is not null)
                .ToDictionary(f => f.Column!);
            foreach (var field in table.Fields
                .Where(f => f.ForeignKey is not null)) {
                var target = ResolveTable(field.ForeignKey!.TableName!);
                var relation = field.ForeignKey.Relation;
                var thisColumns = relation is not null
                    ? relation.From.ToList()
                    : new List<string> { field.Column! };
                var thisFields = thisColumns
                    .Select(column => fieldByColumn[column].Name!)
                    .ToList();
                var targetColumns = relation is not null
                    ? relation.To.ToList()
                    : new List<string> {
                        target.PrimaryKeyFields.Single().Column!,
                    };
                var lookup = new Dictionary<string, RowName>();
                foreach (var targetRow in GetRawTable(target).Rows) {
                    var key = RowName.Key(targetColumns
                        .Select(column => targetRow[column]).ToList());
                    lookup[key] = RowName.Compute(target, targetRow);
                }
                resolutions[field.Name!] = new FkResolution(
                    thisColumns, thisFields, lookup);
            }
            _fkResolutionCache[table.Table!] = resolutions;
            return resolutions;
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
