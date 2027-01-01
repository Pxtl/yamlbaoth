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
                    var tableRows = DataTreeReader.ReadDatasetFile(
                        dataTreePath,
                        table);
                    DeployLevel(db, table, tableRows, isDryRun, reports, strategy);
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
        IDeploymentStrategy strategy
    ) {
        reports.Add(DeployTable(db, table, rows, isDryRun, strategy));
        foreach (var child in table.Children) {
            DeployLevel(
                db,
                child,
                FlattenChildRows(rows, table, child),
                isDryRun,
                reports,
                strategy);
        }
    }

    private static TableDeployReport DeployTable(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbdsRow> ybdsRows,
        bool isDryRun,
        IDeploymentStrategy strategy
    ) {
        if (!db.TableExists(table.Table!)) {
            throw new YamlbaothException(
                $"table '{table.Table}' was not found in the database");
        }
        var fields = table.Fields.Where(f => !f.DoIgnore).ToList();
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
        var columnRows = ybdsRows
            .Select(row => new YbdsRow(
                fields.ToDictionary(f => f.Column!, f => row[f.Name!]),
                row.ChildRows))
            .ToList();
        var ybRawTable = new YbRawTable(table, columnRows);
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

    private static void AddAutoColumns(
        IReadOnlyList<YbdsRow> rows,
        YbindTable table,
        List<YbindField> fields
    ) {
        if (!table.DoAutoColumns) {
            return;
        }
        var declared = new HashSet<string>(
            fields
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
