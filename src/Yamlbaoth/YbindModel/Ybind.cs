using Microsoft.Data.Sqlite;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// The parsed and resolved ybind file: the definition of a yamlbaoth project.
/// </summary>
/// <param name="Version">The declared yamlbaoth-version (semver).</param>
/// <param name="DataTreeDirectoryPath">
/// The data-tree root directory. Relative when parsed from a ybind file; an
/// absolute path once <see cref="Build"/> has resolved it against the ybind
/// file's directory.
/// </param>
/// <param name="ConnectionString">
/// The database connection string. The raw value when parsed; the resolved
/// value (relative data source made absolute) once built.
/// </param>
/// <param name="Layers">The declared layers (exactly one for now).</param>
/// <param name="Database">The database section.</param>
public sealed record class Ybind(
    string Version,
    string DataTreeDirectoryPath,
    string ConnectionString,
    IReadOnlyList<YbindLayer> Layers,
    YbindDatabase Database) {
    /// <summary>
    /// Loads the ybind file at <paramref name="path"/> and resolves its
    /// data-tree directory and connection string against the ybind file's
    /// directory, returning a fully-resolved <see cref="Ybind"/> ready to be
    /// passed to the <see cref="Deployment.Deployer"/> or
    /// <see cref="Deployment.Exporter"/>.
    /// </summary>
    /// <param name="path">Path to the ybind file.</param>
    /// <param name="connectionStringOverride">
    /// Overrides the ybind's default connection string when given.
    /// </param>
    public static Ybind Build(
        string path,
        string? connectionStringOverride = null) {
        var ybind = YbindParser.ParseFile(path);
        var ybindDirectory =
            Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;
        var dataTreeDirectoryPath = Path.GetFullPath(
            Path.Combine(ybindDirectory, ybind.DataTreeDirectoryPath));
        var connectionString = ResolveConnectionString(
            connectionStringOverride ?? ybind.ConnectionString,
            ybindDirectory);
        return ybind with {
            DataTreeDirectoryPath = dataTreeDirectoryPath,
            ConnectionString = connectionString,
        };
    }

    private static string ResolveConnectionString(
        string raw,
        string ybindDirectory) {
        var builder = new SqliteConnectionStringBuilder(raw);
        if (builder.DataSource is string dataSource
            && !Path.IsPathRooted(dataSource)) {
            builder.DataSource = Path.GetFullPath(
                Path.Combine(ybindDirectory, dataSource));
        }
        return builder.ConnectionString;
    }
}
