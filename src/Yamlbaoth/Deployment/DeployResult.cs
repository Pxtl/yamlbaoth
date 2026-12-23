namespace Yamlbaoth.Deployment;

/// <summary>
/// The merge result for one table.
/// </summary>
/// <param name="TableName">The ybind table name.</param>
/// <param name="Inserts">Rows inserted (or to be inserted, on a dry run).</param>
/// <param name="Updates">Rows updated (or to be updated, on a dry run).</param>
/// <param name="Deletes">Rows deleted (or to be deleted, on a dry run).</param>
public sealed record class TableDeployReport(
    string TableName,
    int Inserts,
    int Updates,
    int Deletes);

/// <summary>
/// The result of a deploy operation.
/// </summary>
/// <param name="Tables">One report per table, in the ybind's declared order.</param>
public sealed record class DeployResult(
    IReadOnlyList<TableDeployReport> Tables);
