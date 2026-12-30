using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Deployment;

/// <summary>
/// Resolves a ybind <c>database.strategy</c> name to its
/// <see cref="IDeploymentStrategy"/> implementation.
/// </summary>
public static class DeploymentStrategies {
    public static IDeploymentStrategy Create(string name) {
        return name switch {
            DeploymentStrategy.InMemoryMerge => new InMemoryMergeStrategy(),
            DeploymentStrategy.RowReader => new RowReaderStrategy(),
            DeploymentStrategy.Merge => new MergeStrategy(),
            _ => throw new YamlbaothException($"unknown strategy '{name}'"),
        };
    }
}
