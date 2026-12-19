
namespace YamlBaoth.Tests;

public class DataTreeReaderTests {
    private sealed class TempFile : IDisposable {
        public string Path { get; }

        public TempFile(string content) {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "yamlbaoth-tests",
                $"{Guid.NewGuid():N}.ybds.yaml");
            Directory.CreateDirectory(
                System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, content);
        }

        public void Dispose() {
            try {
                File.Delete(Path);
            } catch (IOException) {
            }
        }
    }

    private static YbindField Field(
        string name,
        bool isPrimary = false,
        bool doIgnore = false)
        => new(name, name, isPrimary, doIgnore);

    private static YbindTable Table(params YbindField[] fields)
        => new(
            "main.items",
            "items",
            true,
            true,
            true,
            fields,
            Array.Empty<YbindChild>());

    private static YbindTable TableWithChildren(params YbindChild[] children)
        => new(
            "main.items",
            "items",
            true,
            true,
            true,
            new[] { Field("id", true), Field("label") },
            children);

    private static YbindChild Child(
        string table,
        string[] from,
        string[] to,
        params YbindField[] fields) {
        var allFields = fields
            .Concat(to.Select(c => new YbindField(c, c, true, false)))
            .ToArray();
        return new YbindChild(
            new YbindTable(
                table,
                table.Substring(table.IndexOf('.') + 1),
                true,
                true,
                true,
                allFields,
                Array.Empty<YbindChild>()),
            from,
            to);
    }

    [Fact]
    public void ReadTableFile_AllValueTypes_ReadsRows() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  count: 3.5\n"
            + "  label: \"alpha\"\n"
            + "  active: true\n"
            + "  note: ~\n");
        var table = Table(Field("id", true), Field("count"), Field("label"),
            Field("active"), Field("note"));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        var row = rows.Should().ContainSingle().Which;
        row.Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> {
                ["id"] = 1L,
                ["count"] = 3.5,
                ["label"] = "alpha",
                ["active"] = true,
                ["note"] = null,
            });
        row.Children.Should().BeEmpty();
    }

    [Fact]
    public void ReadTableFile_NumericPrimaryKeys_SortedNumerically() {
        using var file = new TempFile(
            "- id: 10\n"
            + "- id: 2\n"
            + "- id: 1\n");
        var table = Table(Field("id", true));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        rows.Select(r => (long)(r["id"]!)).Should().BeEquivalentTo(
            new long[] { 1, 2, 10 });
    }

    [Fact]
    public void ReadTableFile_StringPrimaryKeys_SortedOrdinal() {
        using var file = new TempFile(
            "- id: \"b\"\n"
            + "- id: \"a\"\n"
            + "- id: \"B\"\n");
        var table = Table(Field("id", true));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        rows.Select(r => (string)(r["id"]!)).Should().BeEquivalentTo(
            new[] { "B", "a", "b" });
    }

    [Fact]
    public void ReadTableFile_CompositePrimaryKey_SortedByAllKeys() {
        using var file = new TempFile(
            "- a: \"x\"\n"
            + "  b: 2\n"
            + "- a: \"x\"\n"
            + "  b: 1\n"
            + "- a: \"y\"\n"
            + "  b: 0\n");
        var table = Table(Field("a", true), Field("b", true));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        var keys = rows
            .Select(r => ((string)(r["a"]!), (long)(r["b"]!)))
            .ToArray();
        keys.Should().BeEquivalentTo(
            [
                ("x", 1L),
                ("x", 2L),
                ("y", 0L),
            ],
            o => o.WithStrictOrdering());
    }

    [Fact]
    public void ReadTableFile_DuplicatePrimaryKey_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "- id: 1\n");
        var table = Table(Field("id", true));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*same primary key more than once*");
    }

    [Fact]
    public void ReadTableFile_MissingPrimaryKeyValue_Throws() {
        using var file = new TempFile("- label: \"alpha\"\n");
        var table = Table(Field("id", true), Field("label"));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*missing its primary key*");
    }

    [Fact]
    public void ReadTableFile_UnknownField_Throws() {
        using var file = new TempFile("- id: 1\n  bogus: 2\n");
        var table = Table(Field("id", true));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*'bogus'*");
    }

    [Fact]
    public void ReadTableFile_IgnoredFields_AreNotReadable() {
        using var file = new TempFile("- id: 1\n  label: \"x\"\n");
        var table = Table(Field("id", true), Field("label", doIgnore: true));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*'label'*");
    }

    [Fact]
    public void ReadTableFile_NonScalarValue_Throws() {
        using var file = new TempFile("- id: 1\n  label: [1, 2]\n");
        var table = Table(Field("id", true), Field("label"));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*scalar*");
    }

    [Fact]
    public void ReadTableFile_EmptyFile_ReturnsNoRows() {
        using var file = new TempFile("");
        var table = Table(Field("id", true));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        rows.Should().BeEmpty();
    }

    [Fact]
    public void ReadTableFile_MissingFile_Throws() {
        var table = Table(Field("id", true));
        var path = Path.Combine(
            Path.GetTempPath(),
            $"yamlbaoth-{Guid.NewGuid():N}-missing.yaml");

        var action = () => DataTreeReader.ReadTableFile(path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*no data-tree file*");
    }

    [Fact]
    public void ReadTableFile_Children_ReadNestedRows() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  label: \"alpha\"\n"
            + "  tags:\n"
            + "    - id: 1\n"
            + "      label: \"a\"\n"
            + "    - id: 0\n"
            + "      label: \"b\"\n"
            + "- id: 2\n"
            + "  label: \"beta\"\n"
            + "  tags:\n"
            + "    - id: 0\n"
            + "      label: \"c\"\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        rows.Should().HaveCount(2);
        var first = rows[0];
        first["id"].Should().Be(1L);
        first.Children.Should().ContainSingle();
        var firstChildren = first.Children[0].Rows;
        firstChildren.Should().HaveCount(2);
        firstChildren[0].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 0L, ["label"] = "b" });
        firstChildren[1].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 1L, ["label"] = "a" });
        rows[1]["id"].Should().Be(2L);
        var second = rows[1].Children.Should().ContainSingle().Which;
        second.Rows.Should().ContainSingle();
        second.Rows[0].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 0L, ["label"] = "c" });
    }

    [Fact]
    public void ReadTableFile_ChildRow_DeclaresRelationColumn_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  tags:\n"
            + "    - id: 0\n"
            + "      item-id: 1\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*'item-id'*implied*");
    }

    [Fact]
    public void ReadTableFile_ChildRow_MissingPrimaryKey_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  tags:\n"
            + "    - label: \"a\"\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*missing its primary key column 'id'*");
    }

    [Fact]
    public void ReadTableFile_ChildRow_UnknownField_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  tags:\n"
            + "    - id: 0\n"
            + "      bogus: 9\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*'bogus'*");
    }

    [Fact]
    public void ReadTableFile_ChildrenNotAList_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  tags: 5\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*to be a list*");
    }

    [Fact]
    public void ReadTableFile_ChildUnderNullRelationValue_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  label: ~\n"
            + "  tags:\n"
            + "    - id: 0\n"
            + "      label: \"a\"\n");
        var table = TableWithChildren(
            Child(
                "main.tags",
                ["label"],
                ["item-label"],
                Field("id", true),
                Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*relation column) is null*");
    }

    [Fact]
    public void ReadTableFile_ChildDuplicateKey_Throws() {
        using var file = new TempFile(
            "- id: 1\n"
            + "  tags:\n"
            + "    - id: 0\n"
            + "      label: \"a\"\n"
            + "    - id: 0\n"
            + "      label: \"b\"\n");
        var table = TableWithChildren(
            Child("main.tags", ["id"], ["item-id"], Field("id", true), Field("label")));

        var action = () => DataTreeReader.ReadTableFile(file.Path, table);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*'tags'*same primary key more than once*");
    }
}
