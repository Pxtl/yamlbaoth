using System.Text.Json.Serialization;

namespace Yamlbaoth.YbindModel;

/// <summary>
/// A database table declaration within a <see cref="YbindLayer"/>.
/// </summary>
/// <remarks>
/// <see cref="YbindChild"/> is a table that is declared as a child of
/// another table, so it is a subclass of this record and shares all of
/// these members; a child adds only its <c>Relation</c>.
/// </remarks>
public record YbindTable {
    /// <summary>
    /// The fully-qualified table reference, in <c>schema.tablename</c> form.
    /// </summary>
    public string? Table { get; init; }
    /// <summary>
    /// The table's name within the data tree.
    /// </summary>
    public string? Name { get; init; }
    /// <summary>
    /// When true, database columns of this table that are not declared in the
    /// ybind are exported as nullable unknown-type fields, and columns found
    /// in the data tree are deployed.
    /// </summary>
    public bool DoAutoColumns { get; init; } = true;
    /// <summary>
    /// Whether deploy may insert new rows into this table.
    /// </summary>
    public bool DoInsert { get; init; }
    /// <summary>
    /// Whether deploy may update existing rows of this table.
    /// </summary>
    public bool DoUpdate { get; init; }
    /// <summary>
    /// Whether deploy may delete rows of this table missing from the data tree.
    /// </summary>
    public bool DoDelete { get; init; }
    /// <summary>
    /// The table's column declarations, in declared order.
    /// </summary>
    public IList<YbindField> Fields { get; init; } = new List<YbindField>();
    /// <summary>
    /// The table's child-table declarations, in declared order.
    /// </summary>
    public IList<YbindChild> Children { get; init; } =
        new List<YbindChild>();
    /// <summary>
    /// The table's primary-key fields, in declared order. Computed; not read
    /// from the ybind file.
    /// </summary>
    [JsonIgnore]
    public IReadOnlyList<YbindField> PrimaryKeyFields
        => Fields.Where(f => f.IsPrimary == true).ToList();
}
