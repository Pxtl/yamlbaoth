using YamlBaoth.DataTree;
using YamlBaoth.Database;
using YamlBaoth.Ybind;

namespace YamlBaoth.Deployment;

/// <summary>
/// Deploys the data tree to the database. The only strategy for now is
/// "merge": rows of the data tree missing from the database are inserted,
/// rows present in both are updated when they differ, and rows of the
/// database missing from the data tree are deleted.
/// </summary>
public static class Deployer {
    /// <summary>
    /// Deploys the data tree declared by the ybind file at
    /// <paramref name="ybindPath"/>.
    /// </summary>
    /// <param name="ybindPath">Path to the ybind file.</param>
    /// <param name="connectionStringOverride">
    /// Overrides the ybind's default connection string when given.
    /// </param>
    /// <param name="isDryRun">
    /// When true, computes and reports the changes without touching the
    /// database.
    /// </param>
    public static DeployResult Deploy(
        string ybindPath,
        string? connectionStringOverride = null,
        bool isDryRun = false) {
        var context = YbindContext.Load(ybindPath, connectionStringOverride);
        using var db = new SqliteDatabase(context.ConnectionString);
        var reports = new List<TableDeployReport>();
        if (!isDryRun) {
            db.BeginTransaction();
        }
        try {
            foreach (var table in context.Ybind.Layers[0].Tables) {
                var dataTreePath = Path.Combine(
                    context.DataRoot,
                    table.Name + DataTreeReader.FileExtension);
                var tableRows = DataTreeReader.ReadTableFile(dataTreePath, table);
                reports.Add(
                    DeployTable(
                        db,
                        table,
                        tableRows.Select(row => new DataRow(row.Values)).ToList(),
                        isDryRun));
                foreach (var child in table.Children) {
                    reports.Add(
                        DeployTable(
                            db,
                            child.Table,
                            FlattenChildRows(tableRows, table, child),
                            isDryRun));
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

    private static TableDeployReport DeployTable(
        SqliteDatabase db,
        YbindTable table,
        IReadOnlyList<DataRow> ybdsRows,
        bool isDryRun) {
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
                    throw new YamlBaothException(
                        $"table '{table.Name}' has do-insert: false, but the data "
                        + $"tree contains row {entry.Key} missing from the database");
                }
                continue;
            }
            if (!table.DoUpdate && RowDiffers(entry.Value, dbRow, fields)) {
                throw new YamlBaothException(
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
                    throw new YamlBaothException(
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

    /// <summary>
    /// Flattens the child rows of <paramref name="table"/> declared as
    /// <paramref name="child"/> into the child table's rows for deployment: the
    /// child's rows of every parent row, in order, with the relation columns
    /// (<see cref="YbindChild.To"/>) filled from the parent row's relation
    /// columns (<see cref="YbindChild.From"/>).
    /// </summary>
    private static IReadOnlyList<DataRow> FlattenChildRows(
        IReadOnlyList<TableRow> tableRows,
        YbindTable table,
        YbindChild child) {
        var parentFieldByColumn = table.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var childFieldByColumn = child.Table.Fields
            .Where(f => !f.DoIgnore)
            .ToDictionary(f => f.Column);
        var rows = new List<DataRow>();
        foreach (var row in tableRows) {
            var childRows = row.Children.FirstOrDefault(c => c.Child == child)?.Rows;
            if (childRows == null || childRows.Count == 0) {
                continue;
            }
            foreach (var childRow in childRows) {
                var values = childRow.Values
                    .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
                for (var i = 0; i < child.To.Count; i++) {
                    values[childFieldByColumn[child.To[i]].Name] =
                        row.Values[parentFieldByColumn[child.From[i]].Name];
                }
                rows.Add(new DataRow(values));
            }
        }
        var pkFields = child.Table.PrimaryKeyFields.ToList();
        rows.Sort((a, b) => {
            foreach (var field in pkFields) {
                var cmp = RowValueComparer.Compare(a[field.Name], b[field.Name]);
                if (cmp != 0) {
                    return cmp;
                }
            }
            return 0;
        });
        return rows;
    }
}
