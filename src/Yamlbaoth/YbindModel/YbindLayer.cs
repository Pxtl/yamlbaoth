namespace Yamlbaoth.YbindModel;

/// <summary>
/// A layer declaration: a named group of tables sharing one data-tree directory.
/// </summary>
/// <param name="Name">The layer's name.</param>
/// <param name="Tables">The tables declared in this layer.</param>
public sealed record class YbindLayer(
    string Name,
    IReadOnlyList<YbindTable> Tables) {
}
