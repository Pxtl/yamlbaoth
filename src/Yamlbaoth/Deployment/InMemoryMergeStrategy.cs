using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// The InMemoryMerge strategy: the full datasets of both the data tree and
/// the target table are loaded into memory and diffed in C# to decide
/// insert/update/delete/no-op for each row.
/// </summary>
public sealed class InMemoryMergeStrategy : IDeploymentStrategy {
    public string Name => DeploymentStrategy.InMemoryMerge;

    public TableDeployReport Deploy(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        IReadOnlyList<YbdsRow> ybdsRows,
        bool isDryRun
    ) {
        var dbRows = db.ReadTable(
            table.Table!,
            fields.Select(f => f.Column!).ToList(),
            table.PrimaryKeyFields.Select(f => f.Column!).ToList());
        var ybdsMap = ybdsRows.ToDictionary(
            row => PkKey.FromYbdsRow(row, table),
            row => row);
        var dbMap = dbRows.ToDictionary(
            row => PkKey.FromDatabaseRow(row, table),
            row => row);

        var toInsert = new List<YbdsRow>();
        var toUpdate = new List<(
            YbdsRow Ybds,
            IReadOnlyDictionary<string, object?> Db)>();
        foreach (var entry in ybdsMap) {
            if (!dbMap.TryGetValue(entry.Key, out var dbRow)) {
                if (table.DoInsert) {
                    toInsert.Add(entry.Value);
                }
                continue;
            }
            if (table.DoUpdate && RowComparison.AreRowsDifferent(
                entry.Value, dbRow, fields)) {
                toUpdate.Add((entry.Value, dbRow));
            }
        }

        var toDelete = new List<PkKey>();
        foreach (var entry in dbMap) {
            if (!ybdsMap.ContainsKey(entry.Key) && table.DoDelete) {
                toDelete.Add(entry.Key);
            }
        }

        if (!isDryRun) {
            if (toInsert.Count > 0) {
                db.BulkInsert(
                    table.Table!,
                    fields.Select(f => f.Column!).ToList(),
                    toInsert
                        .Select(row => fields.Select(f => row[f.Column!]).ToList())
                        .ToList());
            }
            if (toUpdate.Count > 0) {
                var nonPrimary = fields.Where(f => f.IsPrimary != true).ToList();
                db.BulkUpdate(
                    table.Table!,
                    table.PrimaryKeyFields.Select(f => f.Column!).ToList(),
                    nonPrimary.Select(f => f.Column!).ToList(),
                    toUpdate
                        .Select(entry => {
                            var values = new List<object?>();
                            foreach (var pk in table.PrimaryKeyFields) {
                                values.Add(entry.Ybds[pk.Column!]);
                            }
                            foreach (var f in nonPrimary) {
                                values.Add(entry.Ybds[f.Column!]);
                            }
                            return values;
                        })
                        .ToList());
            }
            if (toDelete.Count > 0) {
                db.BulkDelete(
                    table.Table!,
                    table.PrimaryKeyFields.Select(f => f.Column!).ToList(),
                    toDelete
                        .Select(key => key.ToColumnValues(table).Select(cv => cv.Value).ToList())
                        .ToList());
            }
        }

        return new TableDeployReport(
            table.Name!,
            toInsert.Count,
            toUpdate.Count,
            toDelete.Count);
    }
}
