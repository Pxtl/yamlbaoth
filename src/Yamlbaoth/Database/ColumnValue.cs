using Microsoft.Data.Sqlite;

namespace Yamlbaoth.Database;

/// <summary>
/// A column/value pair used by the row operations of <see cref="SqliteDatabase"/>.
/// </summary>
/// <param name="Column">The database column name.</param>
/// <param name="Value">
/// The value to write: long, double, bool, string, byte[], or null.
/// </param>
public readonly record struct ColumnValue(string Column, object? Value);
