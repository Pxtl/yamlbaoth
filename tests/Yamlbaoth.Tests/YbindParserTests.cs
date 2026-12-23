
namespace Yamlbaoth.Tests;

public class YbindParserTests {
    private const string Valid =
        "yamlbaoth-version: 1.0.0\n"
        + "layers:\n"
        + "  - name: layer\n"
        + "    tables:\n"
        + "      - table: main.items\n"
        + "        fields:\n"
        + "          - id\n"
        + "          - name\n"
        + "database:\n"
        + "  provider: sqlite\n"
        + "  connection-string: \"Data Source=test.db\"\n";

    private static Ybind Parse(string yaml)
        => YbindParser.ParseText(yaml);

    [Fact]
    public void ParseText_ValidMinimal_ParsesWithDefaults() {
        var file = Parse(Valid);

        file.Version.Should().Be("1.0.0");
        file.DataTreeDirectoryPath.Should().Be(".");
        file.Layers.Should().HaveCount(1);

        var layer = file.Layers[0];
        layer.Name.Should().Be("layer");
        layer.Tables.Should().HaveCount(1);

        var table = layer.Tables[0];
        table.Table.Should().Be("main.items");
        table.Name.Should().Be("items");
        table.DoInsert.Should().BeTrue();
        table.DoUpdate.Should().BeTrue();
        table.DoDelete.Should().BeTrue();
        table.Fields.Should().HaveCount(2);
        table.Fields[0].Should()
            .Be(new YbindField("id", "id", true, false));
        table.Fields[1].Should()
            .Be(new YbindField("name", "name", false, false));
        table.PrimaryKeyFields.Should().BeEquivalentTo(new[] { table.Fields[0] });

        file.Database.Should().Be(new YbindDatabase(
            "sqlite",
            "InMemoryMerge"));
        file.ConnectionString.Should().Be("Data Source=test.db");
    }

    [Fact]
    public void ParseText_FullyDeclared_ParsesEverything() {
        var file = Parse(
            "yamlbaoth-version: 1.0.0\n"
            + "data-directory: data\n"
            + "layers:\n"
            + "  - name: layer\n"
            + "    tables:\n"
            + "      - table: main.items\n"
            + "        name: things\n"
            + "        do-insert: false\n"
            + "        do-update: true\n"
            + "        do-delete: no\n"
            + "        fields:\n"
            + "          - column: item_id\n"
            + "            name: id\n"
            + "            is-primary: true\n"
            + "            do-ignore: false\n"
            + "          - column: label\n"
            + "database:\n"
            + "  provider: sqlite\n"
            + "  connection-string: \"Data Source=test.db\"\n"
            + "  strategy: InMemoryMerge\n");

        file.Version.Should().Be("1.0.0");
        file.DataTreeDirectoryPath.Should().Be("data");
        var table = file.Layers[0].Tables[0];
        table.Name.Should().Be("things");
        table.DoInsert.Should().BeFalse();
        table.DoUpdate.Should().BeTrue();
        table.DoDelete.Should().BeFalse();
        table.Fields[0].Should()
            .Be(new YbindField("id", "item_id", true, false));
        table.Fields[1].Should()
            .Be(new YbindField("label", "label", false, false));
        table.PrimaryKeyFields.Should().BeEquivalentTo(new[] { table.Fields[0] });
    }

    [Fact]
    public void ParseText_UnknownMemberAtRoot_Throws() {
        var yaml = Valid + "frobnicate: 1\n";
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*unknown member 'frobnicate'*");
    }

    [Fact]
    public void ParseText_MissingVersion_Throws() {
        var action = () => Parse(
            "layers:\n"
            + "  - name: layer\n"
            + "    tables:\n"
            + "      - table: main.items\n"
            + "        fields:\n"
            + "          - id\n"
            + "database:\n"
            + "  provider: sqlite\n"
            + "  connection-string: \"Data Source=test.db\"\n");
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'yamlbaoth-version'*");
    }

    [Fact]
    public void ParseText_InvalidVersion_Throws() {
        var yaml = Valid.Replace("1.0.0", "abc");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*version*");
    }

    [Fact]
    public void ParseText_EmptyLayers_Throws() {
        var yaml = Valid.Replace(
            "layers:\n"
            + "  - name: layer\n"
            + "    tables:\n"
            + "      - table: main.items\n"
            + "        fields:\n"
            + "          - id\n"
            + "          - name\n",
            "layers: []\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*at least one layer*");
    }

    [Fact]
    public void ParseText_MultipleLayers_Throws() {
        var yaml = Valid.Replace(
            "  - name: layer\n",
            "  - name: layer\n  - name: other\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*multiple layers*");
    }

    [Fact]
    public void ParseText_TableMissingTableMember_Throws() {
        var yaml = Valid.Replace(
            "      - table: main.items\n"
            + "        fields:\n",
            "      - fields:\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'table'*");
    }

    [Fact]
    public void ParseText_TableWithoutSchema_Throws() {
        var yaml = Valid.Replace("table: main.items", "table: items");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'schema.tablename'*");
    }

    [Fact]
    public void ParseText_DuplicateTableNames_Throws() {
        var yaml = Valid.Replace(
            "          - name\n",
            "          - name\n"
            + "      - table: other.items\n"
            + "        fields:\n"
            + "          - id\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*more than once*");
    }

    [Fact]
    public void ParseText_DuplicateColumns_Throws() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - id\n"
            + "          - id\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'id' is declared more than once*");
    }

    [Fact]
    public void ParseText_DuplicateFieldNames_Throws() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - id\n"
            + "          - column: label\n"
            + "            name: id\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'id' is used more than once*");
    }

    [Fact]
    public void ParseText_PrimaryKeyInferredFromFirstIdColumn() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - label\n"
            + "          - user_id\n"
            + "          - other_id\n");
        var file = Parse(yaml);
        var table = file.Layers[0].Tables[0];
        table.PrimaryKeyFields.Should().ContainSingle()
            .Which.Column.Should().Be("user_id");
    }

    [Fact]
    public void ParseText_ExplicitCompositePrimaryKey_Wins() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - column: a\n"
            + "            is-primary: true\n"
            + "          - column: b\n"
            + "            is-primary: true\n"
            + "          - other_id\n");
        var file = Parse(yaml);
        var table = file.Layers[0].Tables[0];
        table.PrimaryKeyFields.Should().HaveCount(2);
        table.PrimaryKeyFields.Select(f => f.Column)
            .Should().BeEquivalentTo(new[] { "a", "b" });
    }

    [Fact]
    public void ParseText_NoPrimaryKey_Throws() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - label\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*no primary key*");
    }

    [Fact]
    public void ParseText_PrimaryAndIgnored_Throws() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - column: id\n"
            + "            is-primary: true\n"
            + "            do-ignore: true\n"
            + "          - name\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*is-primary and do-ignore*");
    }

    [Fact]
    public void ParseText_FieldMissingColumn_Throws() {
        var yaml = Valid.Replace(
            "          - id\n"
            + "          - name\n",
            "          - name: id\n"
            + "          - name\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'column'*");
    }

    [Fact]
    public void ParseText_FieldUnknownMember_Throws() {
        var yaml = Valid.Replace(
            "          - id\n",
            "          - column: id\n"
            + "            frobnicate: 1\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'frobnicate'*");
    }

    [Fact]
    public void ParseText_LayerUnknownMember_Throws() {
        var yaml = Valid.Replace(
            "  - name: layer\n",
            "  - name: layer\n"
            + "    frobnicate: 1\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'frobnicate'*");
    }

    [Fact]
    public void ParseText_TableUnknownMember_Throws() {
        var yaml = Valid.Replace(
            "      - table: main.items\n",
            "      - table: main.items\n"
            + "        frobnicate: 1\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'frobnicate'*");
    }

    [Fact]
    public void ParseText_DatabaseUnknownMember_Throws() {
        var yaml = Valid + "  frobnicate: 1\n";
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'frobnicate'*");
    }

    [Fact]
    public void ParseText_UnknownProvider_Throws() {
        var yaml = Valid.Replace("provider: sqlite", "provider: postgres");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*postgres*");
    }

    [Fact]
    public void ParseText_MissingConnectionString_Throws() {
        var yaml = Valid.Replace(
            "  connection-string: \"Data Source=test.db\"\n", "");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'connection-string'*");
    }

    [Fact]
    public void ParseText_UnknownStrategy_Throws() {
        var yaml = Valid.Replace(
            "  connection-string: \"Data Source=test.db\"\n",
            "  connection-string: \"Data Source=test.db\"\n"
            + "  strategy: replace\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*'replace'*");
    }

    [Fact]
    public void ParseText_NonBooleanDoInsert_Throws() {
        var yaml = Valid.Replace(
            "        fields:\n",
            "        do-insert: maybe\n"
            + "        fields:\n");
        var action = () => Parse(yaml);
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*boolean*");
    }

    [Fact]
    public void ParseText_Empty_Throws() {
        var action = () => Parse("");
        action.Should().Throw<YamlbaothException>()
            .WithMessage("*empty*");
    }
}
