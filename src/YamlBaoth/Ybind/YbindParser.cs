using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;

namespace YamlBaoth.Ybind;

/// <summary>
/// Parses ybind files. Parsing is strict: any unknown member at any level is an
/// error so that typos cannot silently change what gets deployed.
/// </summary>
public static class YbindParser {
    private static readonly Regex Semver =
        new(@"^\d+\.\d+\.\d+([-+][0-9A-Za-z.-]+)?$", RegexOptions.Compiled);

    /// <summary>
    /// Parses the ybind file at <paramref name="path"/>.
    /// </summary>
    public static YbindFile ParseFile(string path) {
        string text;
        using (var reader = new StreamReader(path)) {
            text = reader.ReadToEnd();
        }
        return ParseText(text);
    }

    /// <summary>
    /// Parses ybind file content from a string.
    /// </summary>
    public static YbindFile ParseText(string yaml) {
        YamlStream stream = new();
        using var reader = new StringReader(yaml);
        stream.Load(reader);
        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode == null) {
            throw new YamlBaothException("ybind file is empty");
        }
        return ParseRoot(stream.Documents[0].RootNode);
    }

    private static YbindFile ParseRoot(YamlNode node) {
        var map = RequireMapping(node, "the ybind root");

        string? version = null;
        string? dataDirectory = null;
        YamlNode? layersNode = null;
        YamlNode? databaseNode = null;
        var known = new HashSet<string> {
            "yamlbaoth-version", "data-directory", "layers", "database",
        };
        foreach (var entry in IterateEntries(map, known, "the ybind root")) {
            switch (entry.Key) {
                case "yamlbaoth-version":
                    version = RequireScalar(entry.Value, "yamlbaoth-version").Value;
                    break;
                case "data-directory":
                    dataDirectory = RequireScalar(entry.Value, "data-directory").Value;
                    break;
                case "layers":
                    layersNode = entry.Value;
                    break;
                case "database":
                    databaseNode = entry.Value;
                    break;
            }
        }
        if (version == null) {
            throw Fail(map, "missing required member 'yamlbaoth-version'");
        }
        if (!Semver.IsMatch(version)) {
            throw Fail(
                map,
                $"invalid 'yamlbaoth-version' '{version}': expected semver (eg '1.0.0')");
        }
        if (layersNode == null) {
            throw Fail(map, "missing required member 'layers'");
        }
        if (databaseNode == null) {
            throw Fail(map, "missing required member 'database'");
        }

        var layers = ParseLayers(layersNode);
        var database = ParseDatabase(RequireMapping(databaseNode, "database"));
        return new YbindFile(
            version,
            dataDirectory ?? ".",
            layers,
            database);
    }

    private static IReadOnlyList<YbindLayer> ParseLayers(YamlNode node) {
        if (!(node is YamlSequenceNode seq)) {
            throw Fail(node, "expected 'layers' to be a list of layers");
        }
        var layers = new List<YbindLayer>();
        foreach (var child in seq.Children) {
            layers.Add(ParseLayer(RequireMapping(child, "a layer")));
        }
        if (layers.Count == 0) {
            throw Fail(node, "'layers' must declare at least one layer");
        }
        if (layers.Count > 1) {
            throw Fail(node, $"multiple layers ({layers.Count}) are not yet supported");
        }
        return layers;
    }

    private static YbindLayer ParseLayer(YamlMappingNode map) {
        string? name = null;
        YamlNode? tablesNode = null;
        var known = new HashSet<string> { "name", "tables" };
        foreach (var entry in IterateEntries(map, known, "a layer")) {
            switch (entry.Key) {
                case "name":
                    name = RequireScalar(entry.Value, "layer 'name'").Value;
                    break;
                case "tables":
                    tablesNode = entry.Value;
                    break;
            }
        }
        if (name == null || name.Length == 0) {
            throw Fail(map, "layer is missing required member 'name'");
        }

        var tables = new List<YbindTable>();
        if (tablesNode != null) {
            if (!(tablesNode is YamlSequenceNode seq)) {
                throw Fail(tablesNode, "expected 'tables' to be a list of tables");
            }
            foreach (var child in seq.Children) {
                tables.Add(ParseTable(RequireMapping(child, "a table"), name));
            }
        }
        ValidateTableNames(tables);
        ValidateChildDeclarations(tables);
        return new YbindLayer(name, tables);
    }

    private static YbindTable ParseTable(YamlMappingNode map, string layerName) {
        string? table = null;
        string? name = null;
        bool doInsert = true;
        bool doUpdate = true;
        bool doDelete = true;
        YamlNode? fieldsNode = null;
        YamlNode? childrenNode = null;
        var known = new HashSet<string> {
            "table", "name", "do-insert", "do-update", "do-delete", "fields",
            "children",
        };
        foreach (var entry in IterateEntries(map, known, $"table in layer '{layerName}'")) {
            switch (entry.Key) {
                case "table":
                    table = RequireScalar(entry.Value, "table 'table'").Value;
                    break;
                case "name":
                    name = RequireScalar(entry.Value, "table 'name'").Value;
                    break;
                case "do-insert":
                    doInsert = RequireBool(entry.Value, "table 'do-insert'");
                    break;
                case "do-update":
                    doUpdate = RequireBool(entry.Value, "table 'do-update'");
                    break;
                case "do-delete":
                    doDelete = RequireBool(entry.Value, "table 'do-delete'");
                    break;
                case "fields":
                    fieldsNode = entry.Value;
                    break;
                case "children":
                    childrenNode = entry.Value;
                    break;
            }
        }
        if (table == null || table.Length == 0) {
            throw Fail(map, "table is missing required member 'table'");
        }
        if (table.Count(c => c == '.') != 1) {
            throw Fail(
                map,
                $"table '{table}' must be declared in 'schema.tablename' form");
        }
        if (name != null && name.Length == 0) {
            throw Fail(map, "table 'name' must not be empty");
        }

        var fields = ParseFields(fieldsNode, table);
        var children = ParseChildren(childrenNode, table, fields);
        return new YbindTable(
            table,
            name ?? table.Substring(table.IndexOf('.') + 1),
            doInsert,
            doUpdate,
            doDelete,
            fields,
            children);
    }

    private static IReadOnlyList<YbindField> ParseFields(
        YamlNode? fieldsNode,
        string table) {
        var fields = new List<YbindField>();
        if (fieldsNode != null) {
            if (!(fieldsNode is YamlSequenceNode seq)) {
                throw Fail(fieldsNode, "expected 'fields' to be a list of fields");
            }
            foreach (var child in seq.Children) {
                fields.Add(ParseField(child, table));
            }
        }
        ValidateFields(fields, table);
        return InferPrimaryKey(fields, table);
    }

    private static YbindField ParseField(YamlNode node, string table) {
        if (node is YamlScalarNode scalar) {
            // simple "string" mode: just the column name
            var columnName = scalar.Value;
            if (columnName is null || columnName.Length == 0) {
                throw Fail(node, "a simple field name must not be empty");
            }
            return new YbindField(columnName, columnName, false, false);
        }
        var map = RequireMapping(node, $"a field of table '{table}'");
        string? column = null;
        string? name = null;
        bool isPrimary = false;
        bool doIgnore = false;
        var known = new HashSet<string> { "column", "name", "is-primary", "do-ignore" };
        foreach (var entry in IterateEntries(map, known, $"a field of table '{table}'")) {
            switch (entry.Key) {
                case "column":
                    column = RequireScalar(entry.Value, "field 'column'").Value;
                    break;
                case "name":
                    name = RequireScalar(entry.Value, "field 'name'").Value;
                    break;
                case "is-primary":
                    isPrimary = RequireBool(entry.Value, "field 'is-primary'");
                    break;
                case "do-ignore":
                    doIgnore = RequireBool(entry.Value, "field 'do-ignore'");
                    break;
            }
        }
        if (column == null || column.Length == 0) {
            throw Fail(map, "field is missing required member 'column'");
        }
        if (name == null) {
            name = column;
        }
        if (name.Length == 0) {
            throw Fail(map, "field 'name' must not be empty");
        }
        return new YbindField(name, column, isPrimary, doIgnore);
    }

    private static YbindDatabase ParseDatabase(YamlMappingNode map) {
        string? provider = null;
        string? connectionString = null;
        string? strategyText = null;
        var known = new HashSet<string> { "provider", "connection-string", "strategy" };
        foreach (var entry in IterateEntries(map, known, "database")) {
            switch (entry.Key) {
                case "provider":
                    provider = RequireScalar(entry.Value, "database 'provider'").Value;
                    break;
                case "connection-string":
                    connectionString =
                        RequireScalar(entry.Value, "database 'connection-string'").Value;
                    break;
                case "strategy":
                    strategyText = RequireScalar(entry.Value, "database 'strategy'").Value;
                    break;
            }
        }
        var strategy = strategyText ?? "merge";
        if (provider == null || provider.Length == 0) {
            throw Fail(map, "database is missing required member 'provider'");
        }
        if (provider != "sqlite") {
            throw Fail(
                map,
                $"unknown database provider '{provider}' (only 'sqlite' for now)");
        }
        if (connectionString == null || connectionString.Length == 0) {
            throw Fail(map, "database is missing required member 'connection-string'");
        }
        if (strategy != "merge") {
            throw Fail(
                map,
                $"unknown deployment strategy '{strategy}' (only 'merge' for now)");
        }
        return new YbindDatabase(provider, connectionString, strategy);
    }

    private static void ValidateTableNames(IReadOnlyList<YbindTable> tables) {
        var seen = new HashSet<string>();
        foreach (var table in tables) {
            if (!seen.Add(table.Name)) {
                throw new YamlBaothException(
                    $"table name '{table.Name}' is declared more than once; "
                    + "table names must be unique within their data-tree directory");
            }
        }
    }

    private static void ValidateChildDeclarations(IReadOnlyList<YbindTable> tables) {
        var topLevel = new HashSet<string>(tables.Select(t => t.Table));
        var childParents = new Dictionary<string, string>();
        foreach (var table in tables) {
            foreach (var child in table.Children) {
                if (topLevel.Contains(child.Table.Table)) {
                    throw new YamlBaothException(
                        $"table '{child.Table.Table}' is declared both as a "
                        + $"top-level table and as a child of table '{table.Table}'; "
                        + "a child table must not also be a top-level table");
                }
                if (childParents.TryGetValue(child.Table.Table, out var parent)) {
                    throw new YamlBaothException(
                        $"table '{child.Table.Table}' is declared as a child of both "
                        + $"'" + parent + "' and '" + table.Table
                        + "'; a child table may be declared only once");
                }
                childParents[child.Table.Table] = table.Table;
            }
        }
    }

    private static void ValidateFields(IReadOnlyList<YbindField> fields, string table) {
        var seenColumns = new HashSet<string>();
        var seenNames = new HashSet<string>();
        foreach (var field in fields) {
            if (!seenColumns.Add(field.Column)) {
                throw new YamlBaothException(
                    $"column '{field.Column}' is declared more than once in table '{table}'");
            }
            if (!seenNames.Add(field.Name)) {
                throw new YamlBaothException(
                    $"field name '{field.Name}' is used more than once in table '{table}'");
            }
        }
    }

    private static IReadOnlyList<YbindChild> ParseChildren(
        YamlNode? node,
        string table,
        IReadOnlyList<YbindField> parentFields) {
        if (node == null) {
            return Array.Empty<YbindChild>();
        }
        if (!(node is YamlSequenceNode seq)) {
            throw Fail(node, $"expected 'children' of table '{table}' to be a list");
        }
        var children = new List<YbindChild>();
        foreach (var child in seq.Children) {
            children.Add(
                ParseChild(
                    RequireMapping(child, $"a child of table '{table}'"),
                    table,
                    parentFields));
        }
        var keys = new HashSet<string>(
            parentFields.Where(f => !f.DoIgnore).Select(f => f.Name));
        foreach (var child in children) {
            if (!keys.Add(child.Key)) {
                throw Fail(
                    node,
                    $"child key '{child.Key}' of table '{table}' collides with "
                    + "a field name or a sibling child key");
            }
        }
        return children;
    }

    private static YbindChild ParseChild(
        YamlMappingNode map,
        string parentTable,
        IReadOnlyList<YbindField> parentFields) {
        string? table = null;
        bool doInsert = true;
        bool doUpdate = true;
        bool doDelete = true;
        YamlNode? relationNode = null;
        YamlNode? fieldsNode = null;
        var known = new HashSet<string> {
            "table", "relation", "fields", "do-insert", "do-update", "do-delete",
        };
        foreach (var entry in IterateEntries(map, known, $"a child of table '{parentTable}'")) {
            switch (entry.Key) {
                case "table":
                    table = RequireScalar(entry.Value, "child 'table'").Value;
                    break;
                case "relation":
                    relationNode = entry.Value;
                    break;
                case "fields":
                    fieldsNode = entry.Value;
                    break;
                case "do-insert":
                    doInsert = RequireBool(entry.Value, "child 'do-insert'");
                    break;
                case "do-update":
                    doUpdate = RequireBool(entry.Value, "child 'do-update'");
                    break;
                case "do-delete":
                    doDelete = RequireBool(entry.Value, "child 'do-delete'");
                    break;
            }
        }
        if (table == null || table.Length == 0) {
            throw Fail(map, "child is missing required member 'table'");
        }
        if (table.Count(c => c == '.') != 1) {
            throw Fail(
                map,
                $"child table '{table}' must be declared in 'schema.tablename' form");
        }
        if (fieldsNode == null) {
            throw Fail(map, $"child '{table}' is missing required member 'fields'");
        }

        var fields = ParseFields(fieldsNode, table);
        var relation = ParseRelation(relationNode, map, table);

        var parentColumns = new HashSet<string>(
            parentFields.Where(f => !f.DoIgnore).Select(f => f.Column));
        foreach (var column in relation.From) {
            if (!parentColumns.Contains(column)) {
                throw Fail(
                    map,
                    $"relation 'from' column '{column}' of child '{table}' is "
                    + $"not a column of parent table '{parentTable}'");
            }
        }
        var childColumns = new HashSet<string>(
            fields.Where(f => !f.DoIgnore).Select(f => f.Column));
        foreach (var column in relation.To) {
            if (!childColumns.Contains(column)) {
                throw Fail(
                    map,
                    $"relation 'to' column '{column}' of child '{table}' is not "
                    + "a column of the child table");
            }
        }

        return new YbindChild(
            new YbindTable(
                table,
                table.Substring(table.IndexOf('.') + 1),
                doInsert,
                doUpdate,
                doDelete,
                fields,
                Array.Empty<YbindChild>()),
            relation.From,
            relation.To);
    }

    private static (IReadOnlyList<string> From, IReadOnlyList<string> To) ParseRelation(
        YamlNode? node,
        YamlMappingNode childMap,
        string table) {
        if (node == null) {
            throw Fail(
                childMap,
                $"child '{table}' is missing required member 'relation'");
        }
        var relation = RequireMapping(node, $"the 'relation' of child '{table}'");
        YamlNode? fromNode = null;
        YamlNode? toNode = null;
        var known = new HashSet<string> { "from", "to" };
        foreach (var entry in IterateEntries(
            relation,
            known,
            $"the 'relation' of child '{table}'")) {
            switch (entry.Key) {
                case "from":
                    fromNode = entry.Value;
                    break;
                case "to":
                    toNode = entry.Value;
                    break;
            }
        }
        var from = fromNode == null
            ? throw Fail(
                relation,
                $"the 'relation' of child '{table}' is missing required member 'from'")
            : ParseRelationTuple(fromNode, "from", table);
        var to = toNode == null
            ? throw Fail(
                relation,
                $"the 'relation' of child '{table}' is missing required member 'to'")
            : ParseRelationTuple(toNode, "to", table);
        if (from.Count != to.Count) {
            throw Fail(
                relation,
                $"the 'relation' of child '{table}' has mismatched tuple lengths "
                + $"('from' has {from.Count} columns, 'to' has {to.Count} columns)");
        }
        return (from, to);
    }

    private static IReadOnlyList<string> ParseRelationTuple(
        YamlNode node,
        string member,
        string table) {
        if (!(node is YamlSequenceNode seq)) {
            throw Fail(
                node,
                $"expected relation '{member}' of child '{table}' to be a list of column names");
        }
        var columns = new List<string>();
        foreach (var child in seq.Children) {
            var column = RequireScalar(
                child,
                $"relation '{member}' of child '{table}'").Value;
            if (column == null || column.Length == 0) {
                throw Fail(
                    child,
                    $"relation '{member}' of child '{table}' must not name an empty column");
            }
            columns.Add(column);
        }
        if (columns.Count == 0) {
            throw Fail(
                node,
                $"relation '{member}' of child '{table}' must name at least one column");
        }
        return columns;
    }

    private static IReadOnlyList<YbindField> InferPrimaryKey(
        IReadOnlyList<YbindField> fields,
        string table) {
        // PK fields must not be ignored, since the data tree cannot carry their values.
        foreach (var field in fields.Where(f => f.IsPrimary && f.DoIgnore)) {
            throw new YamlBaothException(
                $"field '{field.Column}' of table '{table}' is both is-primary and "
                + "do-ignore; the primary key must be deployed");
        }

        if (fields.Any(f => f.IsPrimary && !f.DoIgnore)) {
            return fields;
        }

        // Inference: the first declared column ending in "id" is the lone primary key.
        var inferred = fields
            .FirstOrDefault(f => !f.DoIgnore
                && f.Column.EndsWith("id", StringComparison.Ordinal));
        if (inferred == null) {
            throw new YamlBaothException(
                $"table '{table}' has no primary key: declare a field with "
                + "'is-primary: true' or name its key column to end in 'id'");
        }
        return fields
            .Select(f => f == inferred
                ? new YbindField(f.Name, f.Column, true, f.DoIgnore)
                : f)
            .ToList();
    }

    // MARK: - node helpers

    private static YamlMappingNode RequireMapping(YamlNode node, string context) {
        if (node is YamlMappingNode map) {
            return map;
        }
        throw Fail(node, $"expected a mapping (key/value pairs) in {context}");
    }

    private static YamlScalarNode RequireScalar(YamlNode node, string context) {
        if (node is YamlScalarNode scalar) {
            return scalar;
        }
        throw Fail(node, $"expected a single value in {context}");
    }

    private static bool RequireBool(YamlNode node, string context) {
        var scalar = RequireScalar(node, context);
        var value = scalar.Value?.Trim().ToLowerInvariant();
        if (value is "y" or "yes" or "true" or "on") {
            return true;
        }
        if (value is "n" or "no" or "false" or "off") {
            return false;
        }
        throw Fail(node, $"expected a boolean (true/false) in {context}");
    }

    private static IEnumerable<KeyValuePair<string, YamlNode>> IterateEntries(
        YamlMappingNode map,
        ISet<string> known,
        string context) {
        foreach (var entry in map.Children) {
            var keyNode = entry.Key;
            var valueNode = entry.Value;
            var key = keyNode is YamlScalarNode keyScalar && keyScalar.Value is not null
                ? keyScalar.Value
                : throw Fail(keyNode, $"expected a member name in {context}");
            if (!known.Contains(key)) {
                throw Fail(keyNode, $"unknown member '{key}' in {context}");
            }
            yield return new KeyValuePair<string, YamlNode>(key, valueNode);
        }
    }

    private static YamlBaothException Fail(YamlNode node, string message)
        => new($"ybind line {node.Start.Line + 1}: {message}");
}
