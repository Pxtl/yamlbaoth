namespace Yamlbaoth.YbRaw;

using Yamlbaoth.YbindModel;

/// <summary>
/// Builds the pipeline's "shopping list" from a ybind: the ordered list of
/// tables the import/export pipeline processes, shared by both pipelines.
/// This replaces the duplicated topological-order logic in the Exporter and
/// Deployer.
/// </summary>
public static class YbRawPipeline {
    /// <summary>
    /// The ybind's tables in pipeline order: layers in topological order (by
    /// <see cref="YbindLayer.DependsOn"/>), then the tables within each layer
    /// in referenced-before-referencing order (a table before the tables that
    /// reference it via a child relation). Ties keep declaration order, so the
    /// list is stable.
    /// </summary>
    public static IReadOnlyList<YbindTable> BuildShoppingList(Ybind ybind) {
        if (ybind is null) {
            throw new ArgumentNullException(nameof(ybind));
        }

        var result = new List<YbindTable>();
        foreach (var layer in TopologicalLayers(ybind)) {
            result.AddRange(OrderTablesInLayer(layer));
        }
        return result;
    }

    private static IReadOnlyList<YbindLayer> TopologicalLayers(Ybind ybind) {
        var layers = ybind.Layers ?? Array.Empty<YbindLayer>();
        var remaining = new HashSet<string>(layers.Select(l => l.Name!));
        var result = new List<YbindLayer>(layers.Count);

        while (result.Count < layers.Count) {
            var ready = layers.Where(l => remaining.Contains(l.Name!))
                .Where(l => (l.DependsOn ?? Array.Empty<string>())
                    .Where(d => d != l.Name!).All(d => !remaining.Contains(d)))
                .ToList();

            if (ready.Count == 0) {
                throw new InvalidOperationException(
                    $"Circular dependency in layer order: {string.Join(", ", remaining)}.");
            }

            foreach (var layer in ready) {
                result.Add(layer);
                remaining.Remove(layer.Name!);
            }
        }

        return result;
    }

    private static IReadOnlyList<YbindTable> OrderTablesInLayer(YbindLayer layer) {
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
