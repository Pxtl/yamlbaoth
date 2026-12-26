using YamlDotNet.Core;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;
using YamlDotNet.Serialization.ObjectFactories;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// Parses ybind files into <see cref="Ybind"/> objects.
/// </summary>
/// <remarks>
/// This uses the <see cref="Deserializer"/> API to deserialize the
/// <see cref="Ybind"/> model directly, with the
/// <see cref="HyphenatedNamingConvention"/> mapping kebab-case YAML keys to
/// the model's PascalCase properties. The parser is strict about unknown
/// members and validates the parsed model.
/// </remarks>
public static partial class YbindParser {
    /// <summary>
    /// Parses the ybind file at <paramref name="path"/>.
    /// </summary>
    /// <param name="path">The path to the ybind file.</param>
    /// <returns>The parsed <see cref="Ybind"/> object.</returns>
    public static Ybind ParseFile(string path) {
        var text = File.ReadAllText(path);
        return ParseText(text);
    }

    /// <summary>
    /// Parses the ybind file content from <paramref name="yaml"/>.
    /// </summary>
    /// <param name="yaml">The ybind file content.</param>
    /// <returns>The parsed <see cref="Ybind"/> object.</returns>
    public static Ybind ParseText(string yaml) {
        try {
            var deserializer = new DeserializerBuilder()
                .WithNamingConvention(HyphenatedNamingConvention.Instance)
                .WithObjectFactory(YbindObjectFactory.Create)
                .Build();

            var ybind = deserializer.Deserialize<Ybind>(new StringReader(yaml));
            if (ybind is null) {
                throw new YamlbaothException("empty ybind file");
            }
            Validate(ybind);
            return ybind;
        } catch (YamlException ex) {
            throw WrapYamlException(ex);
        }
    }

    private static Exception WrapYamlException(YamlException ex) {
        // YamlDotNet reports unknown members as:
        //   "Property 'X' not found on type 'Y'"
        if (ex.Message.StartsWith("Property '", StringComparison.Ordinal)) {
            var rest = ex.Message.Substring("Property '".Length);
            var end = rest.IndexOf('\'');
            if (end > 0) {
                var name = rest.Substring(0, end);
                return new YamlbaothException($"unknown member '{name}'");
            }
        }
        return new YamlbaothException(
            $"unable to parse ybind file: {ex.Message}", ex);
    }

    private static void Validate(Ybind ybind) {
        if (ybind.YamlbaothVersion is null) {
            throw new YamlbaothException("missing 'yamlbaoth-version'");
        }
        if (!System.Version.TryParse(ybind.YamlbaothVersion, out _)) {
            throw new YamlbaothException(
                $"invalid yamlbaoth version '{ybind.YamlbaothVersion}'");
        }
        if (ybind.Database.Provider is null) {
            throw new YamlbaothException("missing 'provider'");
        } else if (ybind.Database.Provider != "sqlite") {
            throw new YamlbaothException(
                $"unknown provider '{ybind.Database.Provider}'");
        }
        if (ybind.Database.Strategy is null) {
            throw new YamlbaothException("missing 'strategy'");
        } else if (ybind.Database.Strategy != "InMemoryMerge") {
            throw new YamlbaothException(
                $"unknown strategy '{ybind.Database.Strategy}'");
        }
        if (ybind.Database.ConnectionString is null) {
            throw new YamlbaothException("missing 'connection-string'");
        }
        if (ybind.Layers.Count == 0) {
            throw new YamlbaothException(
                "the ybind file must declare at least one layer");
        }
        if (ybind.Layers.Count > 1) {
            throw new YamlbaothException(
                "the ybind file declares multiple layers");
        }
        var layer = ybind.Layers[0];
        if (layer.Name is null) {
            throw new YamlbaothException("missing 'name' in a layer");
        }
        var tableNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in layer.Tables) {
            if (table.Table is null) {
                throw new YamlbaothException("missing 'table' in a table");
            }
            if (table.Table.IndexOf('.') < 0) {
                throw new YamlbaothException(
                    $"table '{table.Table}' must be in 'schema.tablename' " +
                    "form");
            }
            if (table.Name is null) {
                throw new YamlbaothException("missing 'name' in a table");
            }
            if (!tableNames.Add(table.Name)) {
                throw new YamlbaothException(
                    $"table name '{table.Name}' is declared more than " +
                    "once");
            }
            var columns = new HashSet<string>(StringComparer.Ordinal);
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var field in table.Fields) {
                if (field.Column is null) {
                    throw new YamlbaothException(
                        "missing 'column' in a field");
                }
                if (!columns.Add(field.Column)) {
                    throw new YamlbaothException(
                        $"column '{field.Column}' is declared more than " +
                        "once");
                }
                if (field.Name is null) {
                    throw new YamlbaothException(
                        "missing 'name' in a field");
                }
                if (!fieldNames.Add(field.Name)) {
                    throw new YamlbaothException(
                        $"field name '{field.Name}' is used more than " +
                        "once");
                }
                if (field.IsPrimary && field.DoIgnore) {
                    throw new YamlbaothException(
                        $"field '{field.Name}' cannot be both is-primary " +
                        "and do-ignore");
                }
            }
            if (table.PrimaryKeyFields.Count == 0) {
                throw new YamlbaothException(
                    $"table '{table.Name}' has no primary key");
            }
        }
    }
}

internal static class YbindObjectFactory {
    public static object Create(Type type) {
        if (type.IsGenericType &&
            type.GetGenericTypeDefinition() == typeof(IList<>)) {
            var element = type.GetGenericArguments()[0];
            var listType = typeof(List<>).MakeGenericType(element);
            return Activator.CreateInstance(listType)!;
        }
        var ctor = type.GetConstructors()[0];
        var parameters = ctor.GetParameters();
        var args = new object?[parameters.Length];
        for (var i = 0; i < parameters.Length; i++) {
            var p = parameters[i];
            args[i] = p.HasDefaultValue
                ? p.DefaultValue
                : (p.ParameterType.IsValueType
                    ? Activator.CreateInstance(p.ParameterType)
                    : null);
        }
        return ctor.Invoke(args)!;
    }
}
