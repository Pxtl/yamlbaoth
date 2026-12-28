using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// Deserializes a ybind database provider from a YAML scalar, mapping the
/// provider name (case-insensitive) to <see cref="DatabaseProvider"/>. An
/// absent value leaves the provider null; an unknown value is a parse error.
/// </summary>
internal sealed class DatabaseProviderConverter : IYamlTypeConverter {
    public bool Accepts(Type type) {
        if (type == typeof(DatabaseProvider)) {
            return true;
        }
        return Nullable.GetUnderlyingType(type) == typeof(DatabaseProvider);
    }

    public object? ReadYaml(
        IParser parser, Type type, ObjectDeserializer nestedObjectDescriptor) {
        if (parser.Current is not Scalar scalar) {
            throw new YamlException("database provider must be a scalar");
        }
        var value = scalar.Value;
        parser.MoveNext();
        if (Enum.TryParse<DatabaseProvider>(value, ignoreCase: true,
            out var parsed)) {
            return parsed;
        }
        throw new YamlException($"unknown provider '{value}'");
    }

    public void WriteYaml(
        IEmitter emitter, object? value, Type type,
        ObjectSerializer nestedObjectSerializer) {
        throw new NotSupportedException("serialization is not supported");
    }
}
