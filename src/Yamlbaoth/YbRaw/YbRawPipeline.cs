namespace Yamlbaoth.YbRaw;

using Yamlbaoth.YbindModel;

/// <summary>
/// Builds the pipeline's data-request list from a ybind: the ordered list of
/// tables the import/export pipeline processes, shared by both pipelines.
/// This replaces the duplicated topological-sort logic in the Exporter and
/// Deployer.
/// </summary>
public static class YbRawPipeline {
    /// <summary>
    /// The layers topologically sorted by <see cref="YbindLayer.DependsOn"/>,
    /// stable for independent layers. Shared by the import/export pipeline.
    /// </summary>
    public static IReadOnlyList<YbindLayer> SortLayers(IList<YbindLayer> layers) {
        layers ??= Array.Empty<YbindLayer>();
        var byName = layers.ToDictionary(l => l.Name!, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<YbindLayer>(layers.Count);
        foreach (var layer in layers) {
            Visit(layer.Name!, byName, visited, result);
        }

        return result;

        static void Visit(
            string name,
            Dictionary<string, YbindLayer> byName,
            HashSet<string> visited,
            List<YbindLayer> result) {
            if (!visited.Add(name)) {
                return;
            }
            var layer = byName[name];
            foreach (var dep in layer.DependsOn) {
                Visit(dep, byName, visited, result);
            }
            result.Add(layer);
        }
    }

    /// <summary>
    /// The ybind's tables in pipeline order, as the list of data requests the
    /// pipeline makes: layers topologically sorted (by <see
    /// cref="YbindLayer.DependsOn"/>), then the tables within each layer
    /// referenced-before-referencing (a table before the tables that reference
    /// it via a child relation). Ties keep declaration order, so the list is
    /// stable.
    /// </summary>
    public static IReadOnlyList<YbindTable> BuildTopologicallySortedDataRequestList(
        Ybind ybind) {
        if (ybind is null) {
            throw new ArgumentNullException(nameof(ybind));
        }

        var result = new List<YbindTable>();
        foreach (var layer in SortLayers(ybind.Layers)) {
            result.AddRange(SortTablesInLayer(layer));
        }

        return result;
    }

    private static IReadOnlyList<YbindTable> SortTablesInLayer(YbindLayer layer) {
        var result = new List<YbindTable>();
        foreach (var table in layer.Tables) {
            AddTableWithChildren(table, result);
        }

        return result;
    }

    private static void AddTableWithChildren(YbindTable table, List<YbindTable> result) {
        // A table precedes the tables that reference it (its children), so the
        // referenced table is available before the referencing one.
        result.Add(table);
        foreach (var child in table.Children) {
            AddTableWithChildren(child, result);
        }
    }
}
