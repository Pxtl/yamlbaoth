namespace Yamlbaoth.YbindModel;

/// <summary>
/// The database section of the ybind file: default connection settings.
/// </summary>
/// <param name="Provider">The database-provider name (only "sqlite" for now).</param>
/// <param name="ConnectionString">
/// The database connection string. The raw value when parsed; the resolved
/// value (relative data source made absolute) once the ybind is built.
/// </param>
/// <param name="Strategy">The deployment strategy name (only "InMemoryMerge" for now).</param>
public sealed record class YbindDatabase(
    string Provider,
    string ConnectionString,
    string Strategy) {
}
