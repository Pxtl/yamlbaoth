using System.Text.Json.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// The declared Yamlbaoth SQL column type for a ybind field, keyed by the
/// type name used in the ybind file. <see cref="Any"/> (value 0) is the
/// default and means no type constraint is declared.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ColumnType>))]
public enum ColumnType {
    [JsonStringEnumMemberName("any")]
    Any = 0,
    [JsonStringEnumMemberName("string")]
    String,
    [JsonStringEnumMemberName("integer")]
    Integer,
    [JsonStringEnumMemberName("double")]
    Double,
    [JsonStringEnumMemberName("boolean")]
    Boolean,
    [JsonStringEnumMemberName("uuid")]
    Uuid,
    [JsonStringEnumMemberName("blob")]
    Blob,
}
