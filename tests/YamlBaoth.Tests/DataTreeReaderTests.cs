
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
        => new("main.items", "items", true, true, true, true, fields);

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

        rows.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new DataRow(
                new Dictionary<string, object?> {
                    ["id"] = 1L,
                    ["count"] = 3.5,
                    ["label"] = "alpha",
                    ["active"] = true,
                    ["note"] = null,
                }));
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
    public void ReadTableFile_AutoColumns_UnknownFieldsAccepted() {
        using var file = new TempFile("- id: 1\n  bogus: 2\n");
        var table = Table(Field("id", true));

        var rows = DataTreeReader.ReadTableFile(file.Path, table);

        rows.Should().HaveCount(1);
        rows[0]["bogus"].Should().Be(2L);
    }

    [Fact]
    public void ReadTableFile_UnknownField_DoAutoColumnsFalse_Throws() {
        using var file = new TempFile("- id: 1\n  bogus: 2\n");
        var table = new YbindTable(
            "main.items",
            "items",
            false,
            true,
            true,
            true,
            new[] { Field("id", true) });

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
}
