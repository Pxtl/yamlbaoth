namespace Yamlbaoth.YbindModel;

/// <summary>
/// A single column of a <see cref="YbindTable"/> as declared in the ybind file.
/// </summary>
/// <param name="Name">
/// The name the field is known by in the data tree (defaults to <paramref name="Column"/>
/// when the ybind does not declare an explicit name).
/// </param>
/// <param name="Column">The actual database column name.</param>
/// <param name="IsPrimary">
/// Whether this column is part of the table's primary key (explicitly declared,
/// or inferred from a lone first column ending in "id").
/// </param>
/// <param name="DoIgnore">
/// When true, this field is entirely excluded from deploy and export.
/// </param>
public sealed record class YbindField(
    string Name,
    string Column,
    bool IsPrimary,
    bool DoIgnore) {
}
