namespace Yamlbaoth.YbindModel;

/// <summary>
/// A single column of a <see cref="YbindTable"/> as declared in the ybind file.
/// </summary>
public sealed record YbindField {
    /// <summary>
    /// The name of the field as used in the data tree.
    /// </summary>
    public string? Name { get; init; }
    /// <summary>
    /// The actual database column name.
    /// </summary>
    public string? Column { get; init; }
    /// <summary>
    /// Whether this column is part of the table's primary key. True when
    /// explicitly declared or inferred; false when explicitly declared non-primary;
    /// null when neither declared nor inferred.
    /// </summary>
    public bool? IsPrimary { get; init; }
    /// <summary>
    /// When true, this field is entirely excluded from deploy and export.
    /// </summary>
    public bool DoIgnore { get; init; }
    /// <summary>
    /// The declared column data type (e.g. "text", "integer", "real",
    /// "boolean", "blob"). When null, the type is inferred from the database
    /// or from the value.
    /// </summary>
    public string? Type { get; init; }
    /// <summary>
    /// Whether the column is nullable. When true (default), a null value is
    /// allowed. When false, a null value violates the nullity constraint and
    /// fails the deploy or export.
    /// </summary>
    public bool Nullable { get; init; } = true;
}
