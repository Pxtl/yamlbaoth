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
    public void FindByPrimary_ReturnsMatchingRow() {
        var raw = new YbRawTable(Table(), new[] { Row(1L, "North"), Row(2L, "South") });

        raw.FindByPrimary(2L).Should().Be(raw.Rows[1]);
        raw.FindByPrimary(99L).Should().BeNull();
    }

    [Fact]
    public void FindByColumn_ReturnsRowsWithValue() {
        var raw = new YbRawTable(Table(), new[] { Row(1L, "North"), Row(2L, "South") });

        raw.FindByColumn("Name", "South").Should().HaveCount(1);
        raw.FindByColumn("Name", "South").Single().Should().Be(raw.Rows[1]);
        raw.FindByColumn("Name", "Nowhere").Should().BeEmpty();
    }
}
