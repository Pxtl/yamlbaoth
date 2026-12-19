using Microsoft.Data.Sqlite;
using YamlBaoth.Ybind;

namespace YamlBaoth.Deployment;

/// <summary>
/// Resolves the effective settings of a ybind file: the absolute data-tree
/// root directory and the connection string.
/// </summary>
internal sealed class YbindContext {
    public YbindFile Ybind { get; }
    public string YbindDirectory { get; }
    public string DataRoot { get; }
    public string ConnectionString { get; }

    private YbindContext(
        YbindFile ybind,
        string ybindDirectory,
        string dataRoot,
        string connectionString) {
        Ybind = ybind;
        YbindDirectory = ybindDirectory;
        DataRoot = dataRoot;
        ConnectionString = connectionString;
    }

    /// <summary>
    /// Loads the ybind file at <paramref name="ybindPath"/> and resolves the
    /// data-tree root and connection string against the ybind file's
    /// directory.
    /// </summary>
    public static YbindContext Load(
        string ybindPath,
        string? connectionStringOverride) {
        var ybind = YbindParser.ParseFile(ybindPath);
        var ybindDirectory =
            Path.GetDirectoryName(Path.GetFullPath(ybindPath)) ?? string.Empty;
        var dataRoot = Path.GetFullPath(
            Path.Combine(ybindDirectory, ybind.DataDirectory));

        var builder = new SqliteConnectionStringBuilder(
            connectionStringOverride ?? ybind.Database.ConnectionString);
        if (builder.DataSource is string dataSource
            && !Path.IsPathRooted(dataSource)) {
            builder.DataSource = Path.GetFullPath(
                Path.Combine(ybindDirectory, dataSource));
        }
        return new YbindContext(
            ybind,
            ybindDirectory,
            dataRoot,
            builder.ConnectionString);
    }
}
