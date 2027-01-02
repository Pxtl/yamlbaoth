using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;
using Yamlbaoth.YbRaw;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Deploys the data tree to the database. The only strategy for now is
/// "InMemoryMerge": rows of the data tree missing from the database are
/// inserted, rows present in both are updated when they differ, and rows of
/// the database missing from the data tree are deleted.
/// </summary>
public static class Deployer {
    /// <summary>
    /// Deploys the data tree of the given <paramref name="ybind"/> to its
    /// database.
    /// </summary>
    /// <param name="ybind">The resolved ybind to deploy.</param>
    /// <param name="isDryRun">
    /// When true, computes and reports the changes without touching the
    /// database.
    /// </param>
    public static DeployResult Deploy(
        Ybind ybind,
        bool isDryRun = false
    ) {
        using var db = DatabaseFactory.Create(
            ybind.Database!);
        var strategy = DeploymentStrategies.Create(ybind.Database!.Strategy!);
        var reports = new List<TableDeployReport>();
        if (!isDryRun) {
            db.BeginTransaction();
        }
        try {
            // Read every table's data-tree rows up front so the foreign-key
            // resolution can look up the target table's rows.
            var tableRows = new Dictionary<string, IReadOnlyList<YbdsRow>>();
            foreach (var layer in YbRawPipeline.SortLayers(ybind.Layers)) {
                var layerPath = layer.IsDirectory
                    ? Path.Combine(
                        ybind.DataTreeDirectoryPath,
                        layer.Name!)
                    : ybind.DataTreeDirectoryPath;
                foreach (var table in layer.Tables) {
                    var dataTreePath = Path.Combine(
                        layerPath,
                        table.Name! + DataTreeReader.FileExtension);
                    tableRows[table.Name!] =
                        DataTreeReader.ReadDatasetFile(dataTreePath, table);
                }
            }
            foreach (var layer in YbRawPipeline.SortLayers(ybind.Layers)) {
                foreach (var table in layer.Tables) {
                    DeployLevel(
                        db, table, tableRows[table.Name!], isDryRun,
                        reports, strategy, ybind, tableRows);
                }
            }
            if (!isDryRun) {
                db.CommitTransaction();
            }
        } catch {
            db.RollbackTransaction();
            throw;
        }
        return new DeployResult(reports);
    }

    /// <summary>
    /// Deploys <paramref name="rows"/> of <paramref name="table"/> and,
    /// recursively, the flattened child rows of every level beneath it.
    /// </summary>
    private static void DeployLevel(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbdsRow> rows,
        bool isDryRun,
        List<TableDeployReport> reports,
        IDeploymentStrategy strategy,
        Ybind ybind,
        Dictionary<string, IReadOnlyList<YbdsRow>> tableRows
    ) {
        reports.Add(DeployTable(
            db, table, rows, isDryRun, strategy, ybind, tableRows));
        foreach (var child in table.Children) {
            DeployLevel(
                db,
                child,
                FlattenChildRows(rows, table, child),
                isDryRun,
                reports,
                strategy,
                ybind,
                tableRows);
        }
    }

    private static TableDeployReport DeployTable(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbdsRow> ybdsRows,
        bool isDryRun,
        IDeploymentStrategy strategy,
        Ybind ybind,
        Dictionary<string, IReadOnlyList<YbdsRow>> tableRows
    ) {
        if (!db.TableExists(table.Table!)) {
            throw new YamlbaothException(
                $"table '{table.Table}' was not found in the database");
        }
        // Resolve the foreign-key fields: each is replaced by the target row's
        // reference (This) columns, looked up from the target table's rows.
        var fkResolutions = BuildFkResolutions(ybind, table, tableRows);
        ybdsRows = ResolveFkFields(ybdsRows, fkResolutions);
        var fields = table.Fields
            .Where(f => !f.DoIgnore)
            // An object-form foreign-key field carries no column of its own
            // (its reference columns are separate declared fields), so it is
            // not deployed to the database.
            .Where(f => f.ForeignKey?.Relation is null || f.Column is not null)
            .ToList();
        AddAutoColumns(ybdsRows, table, fields);
        foreach (var row in ybdsRows) {
            ConstraintValidator.ValidateRow(
                table.Table!, fields, row.Values);
        }
        var dbColumns = new HashSet<string>(
            db.GetColumns(table.Table!),
            StringComparer.Ordinal);
        foreach (var field in fields) {
            if (!dbColumns.Contains(field.Column!)) {
                throw new YamlbaothException(
                    $"column '{field.Column}' of table '{table.Table}' "
                    + "was not found in the database");
            }
        }

        // The strategy deploys the column-name-keyed rows (the YbRawTable):
        // the field-name-keyed data-tree rows converted to column names.
        var rawRows = ybdsRows
            .Select(row => new YbRawRow(
                fields.ToDictionary(f => f.Column!, f => row[f.Name!])))
            .ToList();
        var ybRawTable = new YbRawTable(table, rawRows);
        return strategy.Deploy(db, table, fields, ybRawTable.Rows, isDryRun);
    }

    /// <summary>
    /// Flattens the child rows of <paramref name="table"/> declared as
    /// <paramref name="childTable"/> into the child table's rows for
    /// deployment: the child's rows of every parent row, in order, with the
    /// relation columns (<see cref="YbindChild.To"/>) filled from the parent
    /// row's relation columns (<see cref="YbindChild.From"/>).
    /// </summary>
    private static IReadOnlyList<YbdsRow> FlattenChildRows(
        IReadOnlyList<YbdsRow> tableRows,
        YbindTable table,
        YbindChild childTable
    ) {
        var parentFieldByColumn = table.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var childFieldByColumn = childTable.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var resultRows = new List<YbdsRow>();
        foreach (var parentRow in tableRows) {
            if (!parentRow.ChildRows.TryGetValue(
                childTable.Key,
                out var childRows)) {
                continue;
            }
            foreach (var childRow in childRows) {
                var values = childRow.Values.ToDictionary(
                    kvp => kvp.Key,
                    kvp => kvp.Value);
                for (var i = 0; i < childTable.To.Count; i++) {
                    values[childFieldByColumn[childTable.To[i]].Name!] =
                        parentRow.Values[
                            parentFieldByColumn[childTable.From[i]].Name!];
                }
                resultRows.Add(new YbdsRow(values, childRow.ChildRows));
            }
        }
        var pkFields = childTable.PrimaryKeyFields.ToList();
        var pkNames = pkFields.Select(f => f.Name!).ToList();
        resultRows.Sort((a, b) =>
            RowValueComparer.CompareRows(a, b, pkNames));
        return resultRows;
    }

    /// <summary>
    /// The deploy-time resolution of one foreign-key field: the field's
    /// reference (This) columns (by field name), the target's is-row-name
    /// field names (in order), and the lookup from a row-name to the target
    /// row's reference column values.
    /// </summary>
    private sealed record FkResolution(
        IReadOnlyList<string> ThisFields,
        IReadOnlyList<string> RowNameFieldNames,
        IReadOnlyDictionary<string, IReadOnlyList<object?>> Lookup);

    /// <summary>
    /// Builds the foreign-key resolutions of <paramref name="table"/>:
    /// one per foreign-key field, mapping each target row's row-name to the
    /// target row's reference column values.
    /// </summary>
    private static Dictionary<string, FkResolution> BuildFkResolutions(
        Ybind ybind,
        YbindTable table,
        Dictionary<string, IReadOnlyList<YbdsRow>> tableRows) {
        var resolutions = new Dictionary<string, FkResolution>();
        var fieldByColumn = table.Fields
            .Where(f => !f.DoIgnore)
            .Where(f => f.ForeignKey?.Relation is null
                || f.Column is not null)
            .ToDictionary(f => f.Column!);
        foreach (var field in table.Fields
            .Where(f => f.ForeignKey is not null)) {
            var target = ybind.Layers
                .SelectMany(layer => layer.Tables)
                .Single(t => t.Name == field.ForeignKey!.TableName!);
            var targetFieldByColumn = target.Fields
                .Where(f => !f.DoIgnore)
                .Where(f => f.ForeignKey?.Relation is null
                    || f.Column is not null)
                .ToDictionary(f => f.Column!);
            var relation = field.ForeignKey!.Relation;
            var thisFields = relation is not null
                ? relation.From
                    .Select(c => fieldByColumn[c]!.Name!).ToList()
                : new List<string> { field.Name! };
            var targetColumns = relation is not null
                ? relation.To
                    .Select(c => targetFieldByColumn[c]!.Name!).ToList()
                : new List<string> {
                    target.PrimaryKeyFields.Single().Name!,
                };
            var rowNameFieldNames = target.Fields
                .Where(f => f.IsRowName)
                .Select(f => f.Name!)
                .ToList();
            var lookup = new Dictionary<string, IReadOnlyList<object?>>();
            foreach (var targetRow in tableRows[target.Name!]) {
                var key = RowName.Key(
                    rowNameFieldNames
                        .Select(name => targetRow[name]).ToList());
                lookup[key] = targetColumns
                    .Select(name => targetRow[name]).ToList();
            }
            resolutions[field.Name!] = new FkResolution(
                thisFields, rowNameFieldNames, lookup);
        }
        return resolutions;
    }

    /// <summary>
    /// The hashtable key of a row-name value: the single value (a scalar) for
    /// a simple row-name, or the tuple of the is-row-name field values (a
    /// mapping) for a composite row-name.
    /// </summary>
    private static string RowNameKey(
        object? rowNameValue,
        IReadOnlyList<string> rowNameFieldNames) {
        if (rowNameValue is Dictionary<string, object?> mapping) {
            return RowName.Key(
                rowNameFieldNames.Select(name => mapping[name]).ToList());
        }
        return RowName.Key(new object?[] { rowNameValue });
    }

    /// <summary>
    /// Resolves the foreign-key fields of the rows: each is replaced by the
    /// target row's reference (This) column values, looked up from the target
    /// table's rows by the row-name.
    /// </summary>
    private static IReadOnlyList<YbdsRow> ResolveFkFields(
        IReadOnlyList<YbdsRow> rows,
        Dictionary<string, FkResolution> fkResolutions) {
        if (fkResolutions.Count == 0) {
            return rows;
        }
        var resolved = new List<YbdsRow>();
        foreach (var row in rows) {
            var values = row.Values.ToDictionary(
                kvp => kvp.Key, kvp => kvp.Value);
            foreach (var resolution in fkResolutions) {
                var rowNameValue = values[resolution.Key];
                var key = RowNameKey(
                    rowNameValue, resolution.Value.RowNameFieldNames);
                if (!resolution.Value.Lookup.TryGetValue(key,
                    out var targetValues)) {
                    throw new YamlbaothException(
                        $"foreign-key field '{resolution.Key}' references a "
                        + "row that was not found in the target table");
                }
                foreach (var fieldName in resolution.Value.ThisFields) {
                    values.Remove(fieldName);
                }
                for (var i = 0; i < resolution.Value.ThisFields.Count; i++) {
                    values[resolution.Value.ThisFields[i]] = targetValues[i];
                }
            }
            resolved.Add(new YbdsRow(values, row.ChildRows));
        }
        return resolved;
    }

    private static void AddAutoColumns(
        IReadOnlyList<YbdsRow> rows,
        YbindTable table,
        List<YbindField> fields
    ) {
        if (!table.DoAutoColumns) {
            return;
        }
        var declared = new HashSet<string>(
            table.Fields
                .SelectMany(f => new[] { f.Name, f.Column })
                .Where(n => n is not null)
                .Select(n => n!),
            StringComparer.Ordinal);
        var autoColumns = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows) {
            foreach (var key in row.Values.Keys) {
                if (!declared.Contains(key)) {
                    autoColumns.Add(key);
                }
            }
        }
        foreach (var column in autoColumns.OrderBy(c => c, StringComparer.Ordinal)) {
            fields.Add(new YbindField {
                Name = column,
                Column = column,
            });
        }
    }
}
