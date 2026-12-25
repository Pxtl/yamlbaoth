using YamlDotNet.Serialization;
using YamlDotNet.Serialization.ObjectFactories;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// Raw deserialization targets for <see cref="YbindParser"/>. They mirror the
/// ybind file's structure but use <c>IList</c> collections and string-typed
/// booleans so the off-the-shelf <c>YamlDotNet</c> deserializer can populate
/// them. <see cref="YbindParser"/> normalizes these into the public model and
/// applies the validation that the serializer intentionally leaves loose.
/// </summary>
internal record RawYbind(
    string? YamlbaothVersion,
    string? DataDirectory,
    IList<RawLayer>? Layers = null,
    RawDatabase? Database = null);

internal record RawLayer(
    string? Name,
    IList<RawTable>? Tables = null);

internal record RawTable(
    string? Table,
    string? Name = null,
    string? DoInsert = null,
    string? DoUpdate = null,
    string? DoDelete = null,
    IList<object>? Fields = null);

internal record RawDatabase(
    string? Provider,
    string? ConnectionString,
    string? Strategy = null);

/// <summary>
/// Instantiates the <see cref="RawYbind"/> graph: records via their primary
/// constructor (applying declared defaults) and <c>IList</c>/<c>IReadOnlyList</c>
/// via their concrete <see cref="List{T}"/> counterparts.
/// </summary>
internal static class YbindObjectFactory {
    private static readonly DefaultObjectFactory Default = new();

    public static object Create(Type type) {
        if (type.IsGenericType
            && (type.GetGenericTypeDefinition() == typeof(IList<>)
                || type.GetGenericTypeDefinition() == typeof(IReadOnlyList<>))) {
            return Activator.CreateInstance(
                typeof(List<>).MakeGenericType(type.GetGenericArguments()[0]))!;
        }
        var ctors = type.GetConstructors();
        if (ctors.Length == 1 && ctors[0].GetParameters().Length > 0) {
            var ps = ctors[0].GetParameters();
            var args = new object?[ps.Length];
            for (var i = 0; i < ps.Length; i++) {
                var pt = ps[i].ParameterType;
                args[i] = ps[i].HasDefaultValue
                    ? ps[i].DefaultValue
                    : pt.IsValueType ? Activator.CreateInstance(pt) : null;
            }
            return ctors[0].Invoke(args)!;
        }
        return Default.Create(type);
    }
}

/// <summary>
/// Maps the kebab-case ybind keys onto the <see cref="RawYbind"/> parameter
/// names, including the members whose case is not a plain first-letter fold.
/// </summary>
internal sealed class KebabNamingConvention : INamingConvention {
    public string Apply(string member) => member switch {
        "YamlbaothVersion" => "yamlbaoth-version",
        "DataDirectory" => "data-directory",
        "ConnectionString" => "connection-string",
        "DoInsert" => "do-insert",
        "DoUpdate" => "do-update",
        "DoDelete" => "do-delete",
        _ => member.Length > 1
            ? char.ToLowerInvariant(member[0]) + member.Substring(1)
            : member.ToLowerInvariant()
    };

    public string Reverse(string member) => member switch {
        "yamlbaoth-version" => "YamlbaothVersion",
        "data-directory" => "DataDirectory",
        "connection-string" => "ConnectionString",
        "do-insert" => "DoInsert",
        "do-update" => "DoUpdate",
        "do-delete" => "DoDelete",
        _ => member.Length > 1
            ? char.ToUpperInvariant(member[0]) + member.Substring(1)
            : member.ToUpperInvariant()
    };
}

/// <summary>
/// Parses ybind files. Parsing uses the off-the-shelf <c>YamlDotNet</c>
/// <see cref="Deserializer"/> (convention-based, and strict about unknown
/// members) rather than a hand-written representation-model walk; the
/// structural validation that matters for a correct deployment is applied
/// afterwards in <see cref="Normalize"/>.
/// </summary>
public static class YbindParser {
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithObjectFactory(new LambdaObjectFactory(YbindObjectFactory.Create))
        .WithNamingConvention(new KebabNamingConvention())
        .Build();

    /// <summary>
    /// Parses the ybind file at <paramref name="path"/>.
    /// </summary>
    public static Ybind ParseFile(string path) {
        using var reader = new StreamReader(path);
        return ParseReader(reader);
    }

    /// <summary>
    /// Parses ybind file content from a string.
    /// </summary>
    public static Ybind ParseText(string yaml) {
        using var reader = new StringReader(yaml);
        return ParseReader(reader);
    }

    private static Ybind ParseReader(TextReader reader) {
        RawYbind? raw;
        try {
            raw =
                Deserializer.Deserialize(reader, typeof(RawYbind)) as RawYbind;
        } catch (YamlDotNet.Core.YamlException ex) {
            var msg = ex.Message;
            const string prefix = "Property '";
            const string suffix = " not found";
            var idx = msg.IndexOf(suffix, StringComparison.Ordinal);
            if (msg.StartsWith(prefix, StringComparison.Ordinal)
                && idx >= 0) {
                var name =
                    msg.Substring(prefix.Length, idx - prefix.Length);
                throw new YamlbaothException(
                    $"unknown member '{name}'", ex);
            }
            throw new YamlbaothException($"ybind: {msg}", ex);
        }
        if (raw is null) {
            throw new YamlbaothException("ybind file is empty");
        }
        return Normalize(raw);
    }

    private static Ybind Normalize(RawYbind raw) {
        if (string.IsNullOrEmpty(raw.YamlbaothVersion)) {
            throw new YamlbaothException(
                "ybind is missing required member 'yamlbaoth-version'");
        }
        if (!Version.TryParse(raw.YamlbaothVersion, out _)) {
            throw new YamlbaothException(
                $"invalid 'yamlbaoth-version' '{raw.YamlbaothVersion}': "
                + "expected a version (eg '1.0.0')");
        }
        var dataDirectory =
            string.IsNullOrEmpty(raw.DataDirectory) ? "." : raw.DataDirectory!;

        if (raw.Layers is null) {
            throw new YamlbaothException("missing required member 'layers'");
        }
        if (raw.Layers.Count == 0) {
            throw new YamlbaothException(
                "'layers' must declare at least one layer");
        }
        if (raw.Layers.Count > 1) {
            throw new YamlbaothException(
                $"multiple layers ({raw.Layers.Count}) are not yet supported");
        }

        var layers = new List<YbindLayer>();
        foreach (var layer in raw.Layers) {
            layers.Add(NormalizeLayer(layer));
        }

        if (raw.Database is null) {
            throw new YamlbaothException("missing required member 'database'");
        }
        var (provider, connectionString, strategy) =
            NormalizeDatabase(raw.Database);

        return new Ybind(
            raw.YamlbaothVersion!,
            dataDirectory,
            connectionString,
            layers,
            new YbindDatabase(provider, strategy));
    }

    private static YbindLayer NormalizeLayer(RawLayer raw) {
        if (string.IsNullOrEmpty(raw.Name)) {
            throw new YamlbaothException(
                "layer is missing required member 'name'");
        }
        var tables = new List<YbindTable>();
        if (raw.Tables is not null) {
            foreach (var table in raw.Tables) {
                tables.Add(NormalizeTable(table, raw.Name!));
            }
        }
        ValidateTableNames(tables);
        return new YbindLayer(raw.Name!, tables);
    }

    private static YbindTable NormalizeTable(RawTable raw, string layerName) {
        if (string.IsNullOrEmpty(raw.Table)) {
            throw new YamlbaothException(
                $"table in layer '{layerName}' is missing required member 'table'");
        }
        if (raw.Table!.Count(c => c == '.') != 1) {
            throw new YamlbaothException(
                $"table '{raw.Table}' must be declared in 'schema.tablename' form");
        }
        var name =
            string.IsNullOrEmpty(raw.Name)
                ? raw.Table!.Substring(raw.Table!.IndexOf('.') + 1)
                : raw.Name!;
        if (name.Length == 0) {
            throw new YamlbaothException("table 'name' must not be empty");
        }

        var doInsert = ParseBool(raw.DoInsert, true, "table 'do-insert'");
        var doUpdate = ParseBool(raw.DoUpdate, true, "table 'do-update'");
        var doDelete = ParseBool(raw.DoDelete, true, "table 'do-delete'");

        var fields = NormalizeFields(raw.Fields, raw.Table!);
        return new YbindTable(
            raw.Table!, name, doInsert, doUpdate, doDelete, fields);
    }

    private static IReadOnlyList<YbindField> NormalizeFields(
        IList<object>? rawFields,
        string table) {
        var fields = new List<YbindField>();
        if (rawFields is not null) {
            foreach (var raw in rawFields) {
                fields.Add(NormalizeField(raw, table));
            }
        }
        ValidateFields(fields, table);
        return InferPrimaryKey(fields, table);
    }

    private static YbindField NormalizeField(object raw, string table) {
        if (raw is string scalar) {
            if (scalar.Length == 0) {
                throw new YamlbaothException(
                    "a simple field name must not be empty");
            }
            return new YbindField(scalar, scalar, false, false);
        }
        if (raw is not System.Collections.IDictionary dict) {
            throw new YamlbaothException(
                $"expected a field to be a column name or a mapping "
                + $"in table '{table}'");
        }
        var knownMembers = new HashSet<string> {
            "column", "name", "is-primary", "do-ignore" };
        foreach (var key in dict.Keys) {
            var keyString = key?.ToString();
            if (!knownMembers.Contains(keyString ?? string.Empty)) {
                throw new YamlbaothException(
                    $"unknown member '{keyString}' in field "
                    + $"of table '{table}'");
            }
        }
        var column = GetMember(dict, "column");
        if (string.IsNullOrEmpty(column)) {
            throw new YamlbaothException(
                "field is missing required member 'column'");
        }
        var name = GetMember(dict, "name") ?? column;
        if (name!.Length == 0) {
            throw new YamlbaothException("field 'name' must not be empty");
        }
        var isPrimary = ParseBool(
            GetMember(dict, "is-primary"), false, "field 'is-primary'");
        var doIgnore = ParseBool(
            GetMember(dict, "do-ignore"), false, "field 'do-ignore'");
        return new YbindField(name, column!, isPrimary, doIgnore);
    }

    private static (
        string Provider,
        string ConnectionString,
        string Strategy) NormalizeDatabase(RawDatabase raw) {
        if (string.IsNullOrEmpty(raw.Provider)) {
            throw new YamlbaothException(
                "database is missing required member 'provider'");
        }
        if (raw.Provider != "sqlite") {
            throw new YamlbaothException(
                $"unknown database provider '{raw.Provider}' "
                + "(only 'sqlite' for now)");
        }
        if (string.IsNullOrEmpty(raw.ConnectionString)) {
            throw new YamlbaothException(
                "database is missing required member 'connection-string'");
        }
        var strategy =
            string.IsNullOrEmpty(raw.Strategy) ? "InMemoryMerge" : raw.Strategy;
        if (strategy != "InMemoryMerge") {
            throw new YamlbaothException(
                $"unknown deployment strategy '{strategy}' "
                + "(only 'InMemoryMerge' for now)");
        }
        return (raw.Provider!, raw.ConnectionString!, strategy);
    }

    private static void ValidateTableNames(IReadOnlyList<YbindTable> tables) {
        var seen = new HashSet<string>();
        foreach (var table in tables) {
            if (!seen.Add(table.Name)) {
                throw new YamlbaothException(
                    $"table name '{table.Name}' is declared more than once; "
                    + "table names must be unique within their data-tree directory");
            }
        }
    }

    private static void ValidateFields(
        IReadOnlyList<YbindField> fields,
        string table) {
        var seenColumns = new HashSet<string>();
        var seenNames = new HashSet<string>();
        foreach (var field in fields) {
            if (!seenColumns.Add(field.Column)) {
                throw new YamlbaothException(
                    $"column '{field.Column}' is declared more than once "
                    + $"in table '{table}'");
            }
            if (!seenNames.Add(field.Name)) {
                throw new YamlbaothException(
                    $"field name '{field.Name}' is used more than once "
                    + $"in table '{table}'");
            }
        }
    }

    private static IReadOnlyList<YbindField> InferPrimaryKey(
        IReadOnlyList<YbindField> fields,
        string table) {
        // PK fields must not be ignored, since the data tree cannot carry
        // their values.
        foreach (var field in fields.Where(f => f.IsPrimary && f.DoIgnore)) {
            throw new YamlbaothException(
                $"field '{field.Column}' of table '{table}' is both "
                + "is-primary and do-ignore; the primary key must be deployed");
        }

        if (fields.Any(f => f.IsPrimary && !f.DoIgnore)) {
            return fields;
        }

        // Inference: the first declared column ending in "id" is the lone
        // primary key.
        var inferred = fields
            .FirstOrDefault(f => !f.DoIgnore
                && f.Column.EndsWith("id", StringComparison.Ordinal));
        if (inferred == null) {
            throw new YamlbaothException(
                $"table '{table}' has no primary key: declare a field with "
                + "'is-primary: true' or name its key column to end in 'id'");
        }
        return fields
            .Select(f => f == inferred
                ? new YbindField(f.Name, f.Column, true, f.DoIgnore)
                : f)
            .ToList();
    }

    private static string? GetMember(
        System.Collections.IDictionary dict,
        string key)
        => dict.Contains(key) ? dict[key]?.ToString() : null;

    private static bool ParseBool(
        string? value,
        bool defaultValue,
        string context) {
        if (value is null) {
            return defaultValue;
        }
        var v = value.Trim().ToLowerInvariant();
        if (v is "y" or "yes" or "true" or "on") {
            return true;
        }
        if (v is "n" or "no" or "false" or "off") {
            return false;
        }
        throw new YamlbaothException(
            $"expected a boolean (true/false) in {context}");
    }
}
