namespace YamlBaoth;

/// <summary>
/// Base exception for all yamlbaoth errors, whether they come from a bad ybind
/// file, a bad data-tree file, or an unexpected database state.
/// </summary>
public class YamlBaothException : Exception {
    public YamlBaothException(string message)
        : base(message) {
    }
}
