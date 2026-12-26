using System.Text.Json.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// A database table declaration within a <see cref="YbindLayer"/>.
/// </summary>
/// <param name="Table">
/// The fully-qualified table reference, in <c>schema.tablename</c> form.
/// </param>
/// <param name="Name">
/// The table's name within the data tree.
/// </param>
/// <param name="DoInsert">Whether deploy may insert new rows into this table.</param>
/// <param name="DoUpdate">Whether deploy may update existing rows of this table.</param>
/// <param name="DoDelete">
/// Whether deploy may delete rows of this table missing from the data tree.
/// </param>
/// <param name="Fields">The table's column declarations, in declared order.</param>
public sealed record class YbindTable(
    string Table,
    string Name,
    bool DoInsert,
    bool DoUpdate,
    bool DoDelete,
    IList<YbindField> Fields) {
    /// <summary>
    /// The table's primary-key fields, in declared order. Computed; not read
    /// from the ybind file.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<YbindField> PrimaryKeyFields
        => Fields.Where(f => f.IsPrimary == true).ToList();
}
