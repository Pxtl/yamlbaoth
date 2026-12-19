using YamlBaoth.Ybind;

namespace YamlBaoth.DataTree;

/// <summary>
/// The rows of one child table nested under a parent row of the data tree.
/// </summary>
/// <param name="Child">
/// The child declaration the rows belong to.
/// </param>
/// <param name="Rows">
/// The child's rows, sorted by the child's primary key. Values are keyed by
/// the child's field names; the relation columns (<see cref="YbindChild.To"/>)
/// are not present, since their values are implied from the parent row.
/// </param>
public sealed record class ChildRows(
    YbindChild Child,
    IReadOnlyList<DataRow> Rows);
