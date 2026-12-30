using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// The Merge strategy: the data-tree rows are pushed into the target SQL
/// server (a temporary staging table) and the insert/update/delete/no-op
/// decision is made within the SQL server, so neither full dataset is held
/// in application memory.
/// </summary>
public sealed class MergeStrategy : IDeploymentStrategy {
    public string Name => DeploymentStrategy.Merge;

    public TableDeployReport Deploy(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        IReadOnlyList<TableRow> ybdsRows,
        bool isDryRun
        ) {
        var columns = fields.Select(f => f.Column!).ToList();
        var primaryKeys = table.PrimaryKeyFields.Select(f => f.Column!).ToList();
        var stagingRows = ybdsRows
            .Select(row => fields.Select(f => row[f.Name!]).ToList())
            .ToList();

        var (inserts, updates, deletes) = db.MergeTable(
            table.Table!,
            columns,
            primaryKeys,
            stagingRows,
            table.DoInsert,
            table.DoUpdate,
            table.DoDelete,
            isDryRun);

        return new TableDeployReport(
            table.Name!, inserts, updates, deletes);
    }
}
