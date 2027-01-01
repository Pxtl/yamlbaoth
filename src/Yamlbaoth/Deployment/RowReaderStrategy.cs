using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;
using Yamlbaoth.YbRaw;

namespace Yamlbaoth.Deployment;

/// <summary>
/// The RowReader strategy: the PK-sorted data-tree rows and the PK-sorted
/// target table are co-iterated with a two-pointer walk. The target is read
/// forward-only (one row at a time), so neither full dataset is held in
/// memory.
/// </summary>
public sealed class RowReaderStrategy : IDeploymentStrategy {
    public string Name => DeploymentStrategy.RowReader;

    public TableDeployReport Deploy(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        IReadOnlyList<YbRawRow> rawRows,
        bool isDryRun
    ) {
        var pkColumns = table.PrimaryKeyFields.Select(f => f.Column!).ToList();
        var columns = fields.Select(f => f.Column!).ToList();

        var sortedRaw = rawRows.ToList();
        sortedRaw.Sort((a, b) =>
            RowValueComparer.CompareRows(a.Values, b.Values, pkColumns));

        var insertCt = 0;
        var updateCt = 0;
        var deleteCt = 0;

        using var reader = db.OpenRowReader(table.Table!, columns, pkColumns);
        var targetHasRow = reader.MoveNext();
        IReadOnlyDictionary<string, object?>? targetRow =
            targetHasRow ? reader.Current : null;

        foreach (var rawRow in sortedRaw) {
            // Target rows strictly before this ybds row have no match: delete.
            while (targetHasRow && ComparePk(targetRow!, rawRow, table) < 0) {
                if (table.DoDelete) {
                    if (!isDryRun) {
                        Delete(db, table, targetRow!);
                    }
                    deleteCt += 1;
                }
                targetHasRow = reader.MoveNext();
                targetRow = targetHasRow ? reader.Current : null;
            }

            if (targetHasRow && ComparePk(targetRow!, rawRow, table) == 0) {
                if (table.DoUpdate && RowComparison.AreRowsDifferent(
                    rawRow, targetRow!, fields)) {
                    if (!isDryRun) {
                        Update(db, table, fields, rawRow);
                    }
                    updateCt += 1;
                }
                targetHasRow = reader.MoveNext();
                targetRow = targetHasRow ? reader.Current : null;
            } else {
                // No target row with this PK (or target exhausted): insert.
                if (table.DoInsert) {
                    if (!isDryRun) {
                        Insert(db, table, fields, rawRow);
                    }
                    insertCt += 1;
                }
            }
        }

        // Remaining target rows have no ybds match: delete.
        while (targetHasRow) {
            if (table.DoDelete) {
                if (!isDryRun) {
                    Delete(db, table, targetRow!);
                }
                deleteCt += 1;
            }
            targetHasRow = reader.MoveNext();
            targetRow = targetHasRow ? reader.Current : null;
        }

        return new TableDeployReport(
            table.Name!, insertCt, updateCt, deleteCt);
    }

    // Compares the target row's PK against the ybds row's PK using the data
    // tree's total ordering, so the two-pointer walk is consistent.
    private static int ComparePk(
        IReadOnlyDictionary<string, object?> targetRow,
        YbRawRow dataRow,
        YbindTable table
    ) {
        foreach (var field in table.PrimaryKeyFields) {
            var cmp = RowValueComparer.Compare(
                targetRow[field.Column!],
                dataRow[field.Column!]);
            if (cmp != 0) {
                return cmp;
            }
        }
        return 0;
    }

    private static void Insert(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        YbRawRow dataRow
    ) {
        db.InsertRow(
            table.Table!,
            fields.Select(f => f.Column!).ToList(),
            fields.Select(f => dataRow[f.Column!]).ToList());
    }

    private static void Update(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        YbRawRow dataRow
    ) {
        var nonPrimary = fields.Where(f => f.IsPrimary != true).ToList();
        var values = nonPrimary
            .Select(f => new ColumnValue(f.Column!, dataRow[f.Column!]))
            .ToList();
        var primaryKeys = table.PrimaryKeyFields
            .Select(f => new ColumnValue(f.Column!, dataRow[f.Column!]))
            .ToList();
        db.UpdateRow(table.Table!, values, primaryKeys);
    }

    private static void Delete(
        IDatabase db,
        YbindTable table,
        IReadOnlyDictionary<string, object?> targetRow
    ) {
        var pkColumns = table.PrimaryKeyFields.Select(f => f.Column!).ToList();
        db.DeleteRow(
            table.Table!,
            pkColumns,
            pkColumns.Select(c => targetRow[c]).ToList());
    }
}
