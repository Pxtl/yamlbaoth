using Microsoft.Data.Sqlite;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// The parsed and resolved ybind file: the definition of a yamlbaoth project.
/// </summary>
public sealed record Ybind {
    /// <summary>
    /// The declared yamlbaoth-version (semver).
    /// </summary>
    public string? YamlbaothVersion { get; init; }
    /// <summary>
    /// The data-tree root directory. Relative when parsed from a ybind file; an
    /// absolute path once <see cref="Build"/> has resolved it against the ybind
    /// file's directory.
    /// </summary>
    public string? DataTreeDirectoryPath { get; init; }
    /// <summary>
    /// The declared layers (exactly one for now).
    /// </summary>
    public IList<YbindLayer> Layers { get; init; } = new List<YbindLayer>();
    /// <summary>
    /// The database section.
    /// </summary>
    public YbindDatabase? Database { get; init; }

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
            Path.Combine(
                ybindDirectory, ybind.DataTreeDirectoryPath!));
        var rawConnectionString =
            connectionStringOverride ?? ybind.Database!.ConnectionString!;
        var connectionString =
            ResolveConnectionString(rawConnectionString, ybindDirectory);
        var database = ybind.Database! with {
            ConnectionString = connectionString,
        };
        return ybind with {
            DataTreeDirectoryPath = dataTreeDirectoryPath,
            Database = database,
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
