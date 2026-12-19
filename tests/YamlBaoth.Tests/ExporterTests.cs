using Microsoft.Data.Sqlite;

namespace YamlBaoth.Tests;

public class ExporterTests {
    private sealed class Fixture : IDisposable {
        public string Root { get; }
        public string DbPath => Path.Combine(Root, "test.db");
        public string YbindPath => Path.Combine(Root, "ybind.yaml");
        public string DataDir => Path.Combine(Root, "data");
        public string DataPath => Path.Combine(DataDir, "items.ybds.yaml");

        public Fixture() {
            Root = Path.Combine(
                Path.GetTempPath(),
                "yamlbaoth-tests",
                $"{Guid.NewGuid():N}");
            Directory.CreateDirectory(Root);
        }

        public void CreateDb(string createSql) {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = createSql;
            cmd.ExecuteNonQuery();
        }

        public void InsertRow(int id, string label) {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO main.items (id, label) VALUES ($id, $label)";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$label", label);
            cmd.ExecuteNonQuery();
        }

        public void WriteYbind() {
            File.WriteAllText(YbindPath,
                "yamlbaoth-version: 1.0.0\n"
                + "data-directory: data\n"
                + "layers:\n"
                + "  - name: test\n"
                + "    tables:\n"
                + "      - table: main.items\n"
                + "        fields:\n"
                + "          - id\n"
                + "          - label\n"
                + "database:\n"
                + "  provider: sqlite\n"
                + $"  connection-string: \"Data Source={DbPath}\"\n");
        }

        public void WriteYbindWithChildren() {
            File.WriteAllText(YbindPath,
                "yamlbaoth-version: 1.0.0\n"
                + "data-directory: data\n"
                + "layers:\n"
                + "  - name: test\n"
                + "    tables:\n"
                + "      - table: main.items\n"
                + "        fields:\n"
                + "          - id\n"
                + "          - label\n"
                + "        children:\n"
                + "          - table: main.tags\n"
                + "            relation:\n"
                + "              from: [id]\n"
                + "              to: [item-id]\n"
                + "            fields:\n"
                + "              - column: id\n"
                + "                is-primary: true\n"
                + "              - column: item-id\n"
                + "                is-primary: true\n"
                + "              - label\n"
                + "database:\n"
                + "  provider: sqlite\n"
                + $"  connection-string: \"Data Source={DbPath}\"\n");
        }

        public void InsertTagRow(long itemId, long id, string label) {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO main.tags (id, \"item-id\", label) "
                + "VALUES ($id, $itemId, $label)";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue("$itemId", itemId);
            cmd.Parameters.AddWithValue("$label", label);
            cmd.ExecuteNonQuery();
        }

        public IReadOnlyList<TableRow> ReadData(YbindTable table)
            => DataTreeReader.ReadTableFile(DataPath, table);

        public static YbindTable ItemsTable(
            params YbindChild[] children)
            => new(
                "main.items",
                "items",
                true,
                true,
                true,
                new[] {
                    new YbindField("id", "id", true, false),
                    new YbindField("label", "label", false, false),
                },
                children);

        public static YbindChild TagsChild() => new(
            new YbindTable(
                "main.tags",
                "tags",
                true,
                true,
                true,
                new[] {
                    new YbindField("id", "id", true, false),
                    new YbindField("item-id", "item-id", true, false),
                    new YbindField("label", "label", false, false),
                },
                Array.Empty<YbindChild>()),
            new[] { "id" },
            new[] { "item-id" });

        public void Dispose() {
            try {
                Directory.Delete(Root, true);
            } catch (IOException) {
            }
        }
    }

    [Fact]
    public void Export_WritesSortedDataTreeFile() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(2, "beta");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(10, "jota");
        fx.WriteYbind();

        Exporter.Export(fx.YbindPath);

        File.Exists(fx.DataPath).Should().BeTrue();
        var rows = fx.ReadData(Fixture.ItemsTable());
        rows.Select(r => (long)(r["id"]!)).Should().BeEquivalentTo(
            new long[] { 1, 2, 10 });
        rows[0]["label"].Should().Be("alpha");
    }

    [Fact]
    public void Export_MissingTable_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.other (id INTEGER PRIMARY KEY)");
        fx.WriteYbind();

        var action = () => Exporter.Export(fx.YbindPath);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*not found in the database*");
    }

    [Fact]
    public void Export_MissingColumn_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY)");
        fx.WriteYbind();

        var action = () => Exporter.Export(fx.YbindPath);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*label*");
    }

    [Fact]
    public void Export_Children_NestedUnderParentRows() {
        using var fx = new Fixture();
        fx.CreateDb(
            "CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT); "
            + "CREATE TABLE main.tags ("
            + "id INTEGER NOT NULL, \"item-id\" INTEGER NOT NULL, "
            + "label TEXT, PRIMARY KEY (id, \"item-id\"))");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "beta");
        fx.InsertTagRow(1, 0, "a");
        fx.InsertTagRow(1, 1, "b");
        fx.InsertTagRow(2, 0, "c");
        fx.WriteYbindWithChildren();

        Exporter.Export(fx.YbindPath);

        var rows = fx.ReadData(Fixture.ItemsTable(Fixture.TagsChild()));
        rows.Should().HaveCount(2);
        var first = rows[0];
        first["id"].Should().Be(1L);
        first.Children.Should().ContainSingle();
        var firstChildren = first.Children[0].Rows;
        firstChildren.Should().HaveCount(2);
        firstChildren[0].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 0L, ["label"] = "a" });
        firstChildren[1].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 1L, ["label"] = "b" });
        var second = rows[1].Children.Should().ContainSingle().Which;
        second.Rows.Should().ContainSingle();
        second.Rows[0].Values.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 0L, ["label"] = "c" });
    }

    [Fact]
    public void Export_OrphanChildRow_Throws() {
        using var fx = new Fixture();
        fx.CreateDb(
            "CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT); "
            + "CREATE TABLE main.tags ("
            + "id INTEGER NOT NULL, \"item-id\" INTEGER NOT NULL, "
            + "label TEXT, PRIMARY KEY (id, \"item-id\"))");
        fx.InsertRow(1, "alpha");
        fx.InsertTagRow(99, 0, "orphan");
        fx.WriteYbindWithChildren();

        var action = () => Exporter.Export(fx.YbindPath);

        action.Should().Throw<YamlBaothException>()
            .WithMessage("*no matching row of parent table*");
    }
}
