namespace YamlBaoth.Ybind;

/// <summary>
/// The database section of the ybind file: default connection settings.
/// </summary>
/// <param name="Provider">The database-provider name (only "sqlite" for now).</param>
/// <param name="ConnectionString">The default connection string.</param>
/// <param name="Strategy">The deployment strategy name (only "merge" for now).</param>
public sealed record class YbindDatabase(
    string Provider,
    string ConnectionString,
    string Strategy) {
}
