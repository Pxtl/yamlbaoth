namespace Yamlbaoth.Tests;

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
        => new() {
            Name = name,
            Column = name,
            IsPrimary = isPrimary,
            DoIgnore = doIgnore,
        };

    private static YbindTable Table(params YbindField[] fields)
        => new() {
            Table = "main.items",
            Name = "items",
            DoInsert = true,
            DoUpdate = true,
            DoDelete = true,
            Fields = fields,
        };

    private static IReadOnlyDictionary<string, IReadOnlyList<TableRow>> NoChildren
        => new Dictionary<string, IReadOnlyList<TableRow>>();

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
            new TableRow(new Dictionary<string, object?> {
                ["id"] = 1L,
                ["count"] = 1.5,
                ["label"] = "alpha",
                ["active"] = true,
                ["note"] = null,
            }, NoChildren),
            new TableRow(new Dictionary<string, object?> {
                ["id"] = 2L,
                ["count"] = 2.25,
                ["label"] = "bêta",
                ["active"] = false,
                ["note"] = "a note",
            }, NoChildren),
        };
        var path = Path.Combine(dir.Path, "sub", "items.ybds.yaml");

        DataTreeWriter.WriteDatasetFile(path, table, rows);
        var read = DataTreeReader.ReadDatasetFile(path, table);

        read.Should().HaveCount(2);
        foreach (var (readRow, row) in read.Zip(rows)) {
            foreach (var field in table.Fields) {
                TableRow.ValuesEqual(
                        readRow.Values[field.Name!],
                        row.Values[field.Name!])
                    .Should()
                    .BeTrue(
                        $"field '{field.Name}' round-tripped to "
                        + $"{readRow.Values[field.Name!]?.GetType().Name ?? "null"}");
            }
        }
    }

    [Fact]
    public void WriteDatasetFile_WritesInGivenOrder() {
        using var dir = new TempDir();
        var table = Table(Field("id", true));
        var rows = new[] {
            new TableRow(
                new Dictionary<string, object?> { ["id"] = 2L },
                NoChildren),
            new TableRow(
                new Dictionary<string, object?> { ["id"] = 1L },
                NoChildren),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        DataTreeWriter.WriteDatasetFile(path, table, rows);
        var text = File.ReadAllText(path);

        text.IndexOf("id: 2").Should().BeGreaterOrEqualTo(0);
        text.IndexOf("id: 2").Should()
            .BeLessThan(text.IndexOf("id: 1"));
    }

    [Fact]
    public void WriteDatasetFile_BlobValue_Throws() {
        using var dir = new TempDir();
        var table = Table(Field("id", true), Field("data"));
        var rows = new[] {
            new TableRow(new Dictionary<string, object?> {
                ["id"] = 1L,
                ["data"] = new byte[] { 1 },
            }, NoChildren),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        var action = () => DataTreeWriter.WriteDatasetFile(path, table, rows);

        action.Should().Throw<YamlbaothException>().WithMessage("*blob*");
    }

    [Fact]
    public void WriteDatasetFile_WritesChildRowsNestedUnderChildTable() {
        using var dir = new TempDir();
        var child = new YbindChild {
            Table = "main.tags",
            Relation = new YbindChildRelation {
                From = new List<string> { "id" },
                To = new List<string> { "item-id" },
            },
            Fields = new[] {
                Field("id", isPrimary: true),
                Field("item-id", isPrimary: true),
                Field("label"),
            },
        };
        var table = new YbindTable {
            Table = "main.items",
            Name = "items",
            DoInsert = true,
            DoUpdate = true,
            DoDelete = true,
            Fields = new[] { Field("id", isPrimary: true), Field("label") },
            Children = new[] { child },
        };
        var rows = new[] {
            new TableRow(
                new Dictionary<string, object?> {
                    ["id"] = 1L,
                    ["label"] = "alpha",
                },
                new Dictionary<string, IReadOnlyList<TableRow>> {
                    [child.Key] = new[] {
                        new TableRow(
                            new Dictionary<string, object?> {
                                ["id"] = 1L,
                                ["label"] = "t1",
                            },
                            NoChildren),
                        new TableRow(
                            new Dictionary<string, object?> {
                                ["id"] = 2L,
                                ["label"] = "t2",
                            },
                            NoChildren),
                    },
                }),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        DataTreeWriter.WriteDatasetFile(path, table, rows);
        var text = File.ReadAllText(path);

        text.Should().Contain($"{child.Key}:");
        text.Should().Contain("t1");
        text.Should().Contain("t2");
    }

    [Fact]
    public void WriteThenRead_ThreeLevelsDeep_RoundTrips() {
        using var dir = new TempDir();
        var grandchild = new YbindChild {
            Table = "main.grandtags",
            Name = "grandtags",
            Relation = new YbindChildRelation {
                From = new List<string> { "id" },
                To = new List<string> { "tag-id" },
            },
            Fields = new[] {
                Field("id", isPrimary: true),
                Field("tag-id", isPrimary: true),
                Field("label"),
            },
        };
        var child = new YbindChild {
            Table = "main.tags",
            Name = "tags",
            Relation = new YbindChildRelation {
                From = new List<string> { "id" },
                To = new List<string> { "item-id" },
            },
            Fields = new[] {
                Field("id", isPrimary: true),
                Field("item-id", isPrimary: true),
                Field("label"),
            },
            Children = new[] { grandchild },
        };
        var table = new YbindTable {
            Table = "main.items",
            Name = "items",
            DoInsert = true,
            DoUpdate = true,
            DoDelete = true,
            Fields = new[] { Field("id", isPrimary: true), Field("label") },
            Children = new[] { child },
        };
        var rows = new[] {
            new TableRow(
                new Dictionary<string, object?> {
                    ["id"] = 1L,
                    ["label"] = "alpha",
                },
                new Dictionary<string, IReadOnlyList<TableRow>> {
                    [child.Key] = new[] {
                        new TableRow(
                            new Dictionary<string, object?> {
                                ["id"] = 1L,
                                ["label"] = "t1",
                            },
                            new Dictionary<string, IReadOnlyList<TableRow>> {
                                [grandchild.Key] = new[] {
                                    new TableRow(
                                        new Dictionary<string, object?> {
                                            ["id"] = 1L,
                                            ["label"] = "g1",
                                        },
                                        NoChildren),
                                },
                            }),
                    },
                }),
        };
        var path = Path.Combine(dir.Path, "items.ybds.yaml");

        DataTreeWriter.WriteDatasetFile(path, table, rows);
        var read = DataTreeReader.ReadDatasetFile(path, table);

        read.Should().HaveCount(1);
        var item = read[0];
        item.Values["label"].Should().Be("alpha");
        item.ChildRows.Should().ContainKey(child.Key);
        var tags = item.ChildRows[child.Key];
        tags.Should().HaveCount(1);
        var tag = tags[0];
        tag.Values["label"].Should().Be("t1");
        tag.ChildRows.Should().ContainKey(grandchild.Key);
        var grandtags = tag.ChildRows[grandchild.Key];
        grandtags.Should().HaveCount(1);
        grandtags[0].Values["label"].Should().Be("g1");
    }
}
