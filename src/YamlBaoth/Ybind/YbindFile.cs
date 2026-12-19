namespace YamlBaoth.Ybind;

/// <summary>
/// The parsed ybind file: the definition of a yamlbaoth project.
/// </summary>
/// <param name="Version">The declared yamlbaoth-version (semver).</param>
/// <param name="DataDirectory">
/// The data-tree root directory, relative to the ybind file's directory
/// ("." when not declared).
/// </param>
/// <param name="Layers">The declared layers (exactly one for now).</param>
/// <param name="Database">The database section.</param>
public sealed record class YbindFile(
    string Version,
    string DataDirectory,
    IReadOnlyList<YbindLayer> Layers,
    YbindDatabase Database) {
}
