using System.Text.Json.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// The database providers supported by the ybind model. Only
/// <see cref="Sqlite"/> is implemented for now; the rest are declared for
/// forward compatibility and rejected by the factory as unsupported.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<DatabaseProvider>))]
public enum DatabaseProvider {
    [JsonStringEnumMemberName("sqlite")]
    Sqlite,
    [JsonStringEnumMemberName("mysql")]
    MySql,
    [JsonStringEnumMemberName("mssql")]
    MsSql,
    [JsonStringEnumMemberName("postgres")]
    Postgres,
}
