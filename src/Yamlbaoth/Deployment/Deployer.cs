using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Deploys the data tree to the database. The only strategy for now is
/// "merge": rows of the data tree missing from the database are inserted,
/// rows present in both are updated when they differ, and rows of the
/// database missing from the data tree are deleted.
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
        bool isDryRun = false) {
        using var db = new SqliteDatabase(ybind.ConnectionString);
        var reports = new List<TableDeployReport>();
        if (!isDryRun) {
            db.BeginTransaction();
        }
        try {
            foreach (var table in ybind.Layers[0].Tables) {
                var dataTreePath = Path.Combine(
                    ybind.DataTreeDirectoryPath,
                    table.Name + DataTreeReader.FileExtension);
                reports.Add(DeployTable(db, table, dataTreePath, isDryRun));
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

    private static TableDeployReport DeployTable(
        SqliteDatabase db,
        YbindTable table,
        string dataTreePath,
        bool isDryRun) {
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

        var ybdsRows = DataTreeReader.ReadTableFile(dataTreePath, table);
        var dbRows = db.ReadTable(
            table.Table,
            fields.Select(f => f.Column).ToList(),
            table.PrimaryKeyFields.Select(f => f.Column).ToList());

        var ybdsMap = ybdsRows.ToDictionary(
            row => PkKey.FromDataRow(row, table),
            row => row);
        var dbMap = dbRows.ToDictionary(
            row => PkKey.FromDatabaseRow(row, table),
            row => row);

        var toInsert = new List<DataRow>();
        var toUpdate = new List<(DataRow Ybds, IReadOnlyDictionary<string, object?> Db)>();
        foreach (var entry in ybdsMap) {
            if (!dbMap.TryGetValue(entry.Key, out var dbRow)) {
                if (table.DoInsert) {
                    toInsert.Add(entry.Value);
                } else {
                    throw new YamlbaothException(
                        $"table '{table.Name}' has do-insert: false, but the data "
                        + $"tree contains row {entry.Key} missing from the database");
                }
                continue;
            }
            if (!table.DoUpdate && RowDiffers(entry.Value, dbRow, fields)) {
                throw new YamlbaothException(
                    $"table '{table.Name}' has do-update: false, but row {entry.Key} "
                    + "differs between the data tree and the database");
            }
            if (RowDiffers(entry.Value, dbRow, fields)) {
                toUpdate.Add((entry.Value, dbRow));
            }
        }

        var toDelete = new List<PkKey>();
        foreach (var entry in dbMap) {
            if (!ybdsMap.ContainsKey(entry.Key)) {
                if (table.DoDelete) {
                    toDelete.Add(entry.Key);
                } else {
                    throw new YamlbaothException(
                        $"table '{table.Name}' has do-delete: false, but the "
                        + $"database contains row {entry.Key} missing from the data tree");
                }
            }
        }

        if (!isDryRun) {
            foreach (var row in toInsert) {
                db.InsertRow(
                    table.Table,
                    fields
                        .Select(f => new ColumnValue(f.Column, row[f.Name]))
                        .ToList());
            }
            foreach (var (ybdsRow, dbRow) in toUpdate) {
                var changed = fields
                    .Where(f => !f.IsPrimary)
                    .Where(f => !RowValueComparer.ValuesEqual(
                        ybdsRow[f.Name],
                        dbRow[f.Column]))
                    .Select(f => new ColumnValue(f.Column, ybdsRow[f.Name]))
                    .ToList();
                if (changed.Count > 0) {
                    db.UpdateRow(
                        table.Table,
                        changed,
                        table.PrimaryKeyFields
                            .Select(f => new ColumnValue(f.Column, ybdsRow[f.Name]))
                            .ToList());
                }
            }
            foreach (var key in toDelete) {
                db.DeleteRow(
                    table.Table,
                    key.ToColumnValues(table));
            }
        }

        return new TableDeployReport(
            table.Name,
            toInsert.Count,
            toUpdate.Count,
            toDelete.Count);
    }

    private static bool RowDiffers(
        DataRow ybdsRow,
        IReadOnlyDictionary<string, object?> dbRow,
        IReadOnlyList<YbindField> fields) {
        foreach (var field in fields) {
            if (!RowValueComparer.ValuesEqual(
                ybdsRow[field.Name],
                dbRow[field.Column])) {
                return true;
            }
        }
        return false;
    }
}
