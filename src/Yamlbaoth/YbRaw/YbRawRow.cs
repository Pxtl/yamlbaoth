namespace Yamlbaoth.YbRaw;

/// <summary>
/// One flat row of a <see cref="YbRawTable"/>, keyed by column name (the raw
/// column, which always exists — unlike a field name, which is an alias that,
/// for inter-ybds relation columns, may be absent). This is the import/export
/// pipeline's row form; it is distinct from the data-tree's row type, which is
/// field-name-keyed and carries nested children. A YbRawRow is flat: child
/// rows are handled at the table level, not carried per row.
/// </summary>
public sealed class YbRawRow : YbRowBase {
    public YbRawRow(IReadOnlyDictionary<string, object?> values)
        : base(values) {
    }
}
