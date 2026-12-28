using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// Deserializes a ybind field's column type from a YAML scalar, mapping the
/// ANSI SQL type name (case-insensitive) to <see cref="ColumnType"/>. An absent
/// value leaves the field at <see cref="ColumnType.Variant"/>; an unknown value
/// is a parse error.
/// </summary>
internal sealed class ColumnTypeConverter : IYamlTypeConverter {
    public bool Accepts(Type type) => type == typeof(ColumnType);

    public object? ReadYaml(
        IParser parser, Type type, ObjectDeserializer nestedObjectDescriptor) {
        if (parser.Current is not Scalar scalar) {
            throw new YamlException("column type must be a scalar");
        }
        var value = scalar.Value;
        parser.MoveNext();
        if (Enum.TryParse<ColumnType>(value, ignoreCase: true,
            out var parsed)) {
            return parsed;
        }
        throw new YamlException($"unknown column type '{value}'");
    }

    public void WriteYaml(
        IEmitter emitter, object? value, Type type,
        ObjectSerializer nestedObjectSerializer) {
        throw new NotSupportedException("serialization is not supported");
    }
}
