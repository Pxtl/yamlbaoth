namespace Yamlbaoth.YbindModel;

/// <summary>
/// A single column of a <see cref="YbindTable"/> as declared in the ybind file.
/// </summary>
/// <param name="Name">
/// The name of the field as used in the data tree.
/// </param>
/// <param name="Column">The actual database column name.</param>
/// <param name="IsPrimary">
/// Whether this column is part of the table's primary key. True when
/// explicitly declared or inferred; false when explicitly declared non-primary;
/// null when neither declared nor inferred.
/// </param>
/// <param name="DoIgnore">
/// When true, this field is entirely excluded from deploy and export.
/// </param>
public sealed record class YbindField(
    string Name,
    string Column,
    bool? IsPrimary,
    bool DoIgnore) {
}
