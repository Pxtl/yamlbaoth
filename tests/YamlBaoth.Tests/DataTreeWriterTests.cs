
namespace YamlBaoth.Tests;

public class DataTreeWriterTests {
    private sealed class TempDir : IDisposable {
        public string Path { get; }

        public TempDir() {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "yamlbaoth-tests",
                $"{Guid.NewGuid():N}");
            Directory.CreateDirectory(Path);
        }

        public void Dispose() {
            try {
                Directory.Delete(Path, true);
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

    private static TableRow Row(
        Dictionary<string, object?> values,
        params ChildRows[] children)
        => new(values, children);

    [Fact]
    public void WriteThenRead_RoundTripsValuesAndTypes() {
        using var dir = new TempDir();
        var table = Table(
            Field("id", true),
            Field("count"),
            Field("label"),
            Field("active"),
            Field("note"));
        var rows = new[] {
            Row(new Dictionary<string, object?> {
                ["id"] = 1L,
                ["count"] = 1.5,
                ["label"] = "alpha",
                ["active"] = true,
                ["note"] = null,
            }),
            Row(new Dictionary<string, object?> {
                ["id"] = 2L,
                ["count"] = 2.25,
                ["label"] = "bêta",
                ["active"] = false,
                ["note"] = "a note",
            }),
        };
        var path = Path.Combine(dir.Path, "sub", "items.ybds.yaml");

        DataTreeWriter.WriteTableFile(path, table, rows);
        var read = DataTreeReader.ReadTableFile(path, table);

        read.Should().HaveCount(2);
        foreach (var (readRow, row) in read.Zip(rows)) {
            foreach (var field in table.Fields) {
                DataRow.ValuesEqual(
                        readRow[field.Name],
                        row[field.Name])
                    .Should()
                    .BeTrue(
                        $"field '{field.Name}' round-tripped to "
                        + $"{readRow[field.Name]?.GetType().Name ?? "null"}");
            }
        }
    }

    [Fact]
    public void WriteTableFile_WritesInGivenOrder() {
        using var dir = new TempDir();
        var table = Table(Field("id", true));
        var rows = new[] {
            Row(new Dictionary<string, object?> { ["id"] = 2L }),
            Row(new Dictionary<string, object?> { ["id"] = 1L }),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        DataTreeWriter.WriteTableFile(path, table, rows);
        var text = File.ReadAllText(path);

        text.IndexOf("id: 2").Should().BeGreaterOrEqualTo(0);
        text.IndexOf("id: 2").Should()
            .BeLessThan(text.IndexOf("id: 1"));
    }

    [Fact]
    public void WriteTableFile_BlobValue_Throws() {
        using var dir = new TempDir();
        var table = Table(Field("id", true), Field("data"));
        var rows = new[] {
            Row(new Dictionary<string, object?> {
                ["id"] = 1L,
                ["data"] = new byte[] { 1 },
            }),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        var action = () => DataTreeWriter.WriteTableFile(path, table, rows);

        action.Should().Throw<YamlBaothException>().WithMessage("*blob*");
    }

    [Fact]
    public void WriteTableFile_Children_WrittenNestedWithoutRelationColumns() {
        using var dir = new TempDir();
        var child = Child(
            "main.tags",
            ["id"],
            ["item-id"],
            Field("id", true),
            Field("label"));
        var table = TableWithChildren(child);
        var rows = new[] {
            Row(
                new Dictionary<string, object?> { ["id"] = 1L, ["label"] = "alpha" },
                new ChildRows(child, new[] {
                    new DataRow(new Dictionary<string, object?> {
                        ["id"] = 0L,
                        ["label"] = "a",
                    }),
                })),
            Row(new Dictionary<string, object?> { ["id"] = 2L, ["label"] = "beta" }),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        DataTreeWriter.WriteTableFile(path, table, rows);
        var read = DataTreeReader.ReadTableFile(path, table);

        read.Should().HaveCount(2);
        var readChild = read[0].Children.Should().ContainSingle().Which;
        readChild.Rows.Should().HaveCount(1);
        readChild.Rows[0].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 0L, ["label"] = "a" });
        read[1].Children.Should().BeEmpty();
    }
}
