namespace Yamlbaoth;

/// <summary>
/// Base exception for all yamlbaoth errors, whether they come from a bad ybind
/// file, a bad data-tree file, or an unexpected database state.
/// </summary>
public class YamlbaothException : Exception {
    public YamlbaothException(string message)
        : base(message) {
    }

    public YamlbaothException(string message, Exception inner)
        : base(message, inner) {
    }
}
