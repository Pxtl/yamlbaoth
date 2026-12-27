namespace Yamlbaoth.YbindModel;

/// <summary>
/// A table declaration that is nested under a parent
/// <see cref="YbindTable"/> in the ybind file.
/// </summary>
/// <remarks>
/// A child is a <see cref="YbindTable"/> that carries a
/// <see cref="Relation"/> to its parent; it shares every other member
/// (the table reference, the name, the do-insert/do-update/do-delete
/// flags, and the fields) with a top-level table.
/// </remarks>
public sealed record YbindChild : YbindTable {
    /// <summary>
    /// The relation between the child and its parent.
    /// </summary>
    public YbindChildRelation? Relation { get; init; }

    /// <summary>
    /// The name of the child's rows within a parent row of the data tree
    /// (the child table's name).
    /// </summary>
    public string Key =>
        Name ?? Table!.Split('.').LastOrDefault() ?? "child";

    /// <summary>
    /// The parent's relation columns.
    /// </summary>
    public IList<string> From => Relation!.From;
    /// <summary>
    /// The child's relation columns.
    /// </summary>
    public IList<string> To => Relation!.To;
}
