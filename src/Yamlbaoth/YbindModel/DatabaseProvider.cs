namespace Yamlbaoth.YbindModel;

/// <summary>
/// The database providers supported by the ybind model. Only
/// <see cref="Sqlite"/> is implemented for now; the rest are declared for
/// forward compatibility and rejected by the factory as unsupported.
/// </summary>
public enum DatabaseProvider {
    Sqlite,
    MySql,
    MsSql,
    Postgres,
}
