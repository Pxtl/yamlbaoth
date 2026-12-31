using Yamlbaoth.DataTree;
using Yamlbaoth.Database;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// A deployment strategy: reconciles the data-tree rows of one table with
/// the target table and reports the insert/update/delete counts. Common
/// preparation (table/column existence, constraint validation, auto columns)
/// is performed by the <see cref="Deployer"/> before this is called.
/// </summary>
public interface IDeploymentStrategy {
    /// <summary>
    /// The strategy name, matching the ybind <c>database.strategy</c> value.
    /// </summary>
    string Name { get; }

    /// <summary>
    /// Reconciles <paramref name="ybdsRows"/> against the target table. When
    /// <paramref name="isDryRun"/> is true, no changes are applied.
    /// </summary>
    TableDeployReport Deploy(
        IDatabase db,
        YbindTable table,
        IReadOnlyList<YbindField> fields,
        IReadOnlyList<TableRow> ybdsRows,
        bool isDryRun);
}
