namespace Yamlbaoth.YbindModel;

/// <summary>
/// The deployment strategy names - the valid values of the ybind's
/// <c>database.strategy</c> field.
/// </summary>
public static class DeploymentStrategy {
    /// <summary>
    /// The full datasets of both sides are loaded into memory and diffed in
    /// C#.
    /// </summary>
    public const string InMemoryMerge = "InMemoryMerge";
    /// <summary>
    /// The data-tree rows are pushed into the target SQL server and the
    /// insert/update/delete/no-op decision is made there.
    /// </summary>
    public const string Merge = "Merge";
    /// <summary>
    /// The PK-sorted source and target are co-iterated with a two-pointer
    /// walk over forward-only readers.
    /// </summary>
    public const string RowReader = "RowReader";

    /// <summary>
    /// All strategy names, in documented order.
    /// </summary>
    public static readonly IReadOnlyList<string> All = new[] {
        InMemoryMerge, RowReader, Merge,
    };
}
