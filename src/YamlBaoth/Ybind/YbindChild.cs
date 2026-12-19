namespace YamlBaoth.Ybind;

/// <summary>
/// A child-table declaration nested under a <see cref="YbindTable"/> in the
/// ybind file.
/// </summary>
/// <param name="Table">
/// The child's table declaration, with its own fields and primary key.
/// </param>
/// <param name="From">
/// The parent's relation columns, in relation order. Each must be a
/// non-ignored column of the parent table.
/// </param>
/// <param name="To">
/// The child's relation columns, in relation order. Each must be a
/// non-ignored column of the child table. These values are implied from the
/// parent row in the data tree and must not be declared there.
/// </param>
public sealed record class YbindChild(
    YbindTable Table,
    IReadOnlyList<string> From,
    IReadOnlyList<string> To) {
    /// <summary>
    /// The name of the child's rows within a parent row of the data tree
    /// (the child table's name).
    /// </summary>
    public string Key => Table.Name;
}
