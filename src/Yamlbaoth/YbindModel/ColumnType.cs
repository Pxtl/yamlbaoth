namespace Yamlbaoth.YbindModel;

/// <summary>
/// The declared SQL column type for a ybind field, keyed by the ANSI SQL type
/// name used in the ybind file. <see cref="Variant"/> (value 0) is the default
/// and means no type constraint is declared.
/// </summary>
public enum ColumnType {
    Variant = 0,
    Nvarchar,
    Integer,
    Double,
    Boolean,
    Blob,
}
