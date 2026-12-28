namespace Yamlbaoth.YbindModel;

/// <summary>
/// The database section of the ybind file: default connection settings.
/// </summary>
public sealed record YbindDatabase {
    /// <summary>
    /// The database provider (only <see cref="DatabaseProvider.Sqlite"/>
    /// is supported for now).
    /// </summary>
    public DatabaseProvider? Provider { get; init; }
    /// <summary>
    /// The database connection string. The raw value when parsed; the resolved
    /// value (relative data source made absolute) once the ybind is built.
    /// </summary>
    public string? ConnectionString { get; init; }
    /// <summary>
    /// The deployment strategy name (only "InMemoryMerge" for now).
    /// </summary>
    public string? Strategy { get; init; }
}
