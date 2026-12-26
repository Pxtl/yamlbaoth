namespace Yamlbaoth.YbindModel;

/// <summary>
/// A layer declaration: a named group of tables sharing one data-tree directory.
/// </summary>
public sealed record YbindLayer {
    /// <summary>
    /// The layer's name.
    /// </summary>
    public string? Name { get; init; }
    /// <summary>
    /// The tables declared in this layer.
    /// </summary>
    public IList<YbindTable> Tables { get; init; } = new List<YbindTable>();
}
