namespace Yamlbaoth;

/// <summary>
/// Extension methods for testing uniqueness of <see cref="IEnumerable{T}"/>
/// elements.
/// </summary>
public static class IsUniqueExtensions {
    /// <summary>
    /// Tests whether all elements in <paramref name="source"/> are distinct
    /// (no duplicates).
    /// </summary>
    /// <param name="source">The sequence to test.</param>
    /// <param name="comparer">
    /// The equality comparer used to test distinctness. When omitted,
    /// <see cref="EqualityComparer{T}.Default"/> is used.
    /// </param>
    /// <typeparam name="T">The element type.</typeparam>
    /// <returns>
    /// True when every element is distinct; false on the first duplicate.
    /// </returns>
    public static bool IsUnique<T>(
        this IEnumerable<T> source,
        IEqualityComparer<T>? comparer = null) {
        var seen = new HashSet<T>(comparer);
        foreach (var item in source) {
            if (!seen.Add(item)) {
                return false;
            }
        }
        return true;
    }
}
