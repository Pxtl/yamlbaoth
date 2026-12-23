namespace Yamlbaoth.YbindModel;

/// <summary>
/// The database section of the ybind file: default connection settings.
/// </summary>
/// <param name="Provider">The database-provider name (only "sqlite" for now).</param>
/// <param name="Strategy">The deployment strategy name (only "InMemoryMerge" for now).</param>
public sealed record class YbindDatabase(
    string Provider,
    string Strategy) {
}
