using Yamlbaoth.DataTree;
using Yamlbaoth.YbindModel;
using Yamlbaoth.YbRaw;

namespace Yamlbaoth.Tests.YbRaw;

public class YbRawTableTests {
    private static readonly IReadOnlyDictionary<string, IReadOnlyList<YbdsRow>> NoChildren =
        new Dictionary<string, IReadOnlyList<YbdsRow>>();

    private static YbdsRow Row(object id, string name) =>
        new(new Dictionary<string, object?> { ["Id"] = id, ["Name"] = name }, NoChildren);

    private static YbindTable Table() {
        var table = new YbindTable { Name = "Region", Table = "Region" };
        table.Fields.Add(new YbindField {
            Name = "Id",
            Column = "Id",
            IsPrimary = true,
            Type = ColumnType.Integer,
            Nullable = false
        });
        table.Fields.Add(new YbindField {
            Name = "Name",
            Column = "Name",
            Type = ColumnType.String,
            Nullable = false
        });
        return table;
    }

    [Fact]
    public void ExposesSchemaAndFlatRows() {
        var table = Table();
        var rows = new[] { Row(1L, "North"), Row(2L, "South") };
        var raw = new YbRawTable(table, rows);

        raw.Table.Should().BeSameAs(table);
        raw.Rows.Should().Equal(rows);
    }

    [Fact]
    public void PrimaryKeyFields_ReflectsIsPrimary() {
        var raw = new YbRawTable(Table(), new[] { Row(1L, "North") });

        raw.PrimaryKeyFields.Should().HaveCount(1);
        raw.PrimaryKeyFields.Single().Name.Should().Be("Id");
    }

    [Fact]
    public void Rows_SortedByPrimaryKey_ForwardOnly() {
        var raw = new YbRawTable(
            Table(),
            new[] { Row(2L, "South"), Row(1L, "North") });

        // The master list is sorted by primary key (forward-only iteration).
        raw.Rows.Select(r => r["Id"]).Should().Equal(1L, 2L);
        raw.Rows.Select(r => r["Name"]).Should().Equal("North", "South");
    }

    [Fact]
    public void BuildForeignKeyIndex_LooksUpByColumnTuple() {
        var raw = new YbRawTable(Table(), new[] { Row(1L, "North"), Row(2L, "South") });
        var nameField = raw.Table.Fields.Single(f => f.Name == "Name");

        // A foreign-key index over the Name column: a hashtable keyed by the
        // column value -> the row, the way a database index works.
        var index = raw.BuildForeignKeyIndex(new[] { nameField });
        index.Count.Should().Be(2);
        index["South"].Should().Be(raw.Rows[1]);
    }
}
