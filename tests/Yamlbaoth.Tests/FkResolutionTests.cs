using Microsoft.Data.Sqlite;

namespace Yamlbaoth.Tests;

/// <summary>
/// Integration tests for foreign-key resolution: the export writes the
/// reference as the target row's row-name (omitting the reference columns)
/// and the deploy resolves the row-name back to the reference columns.
/// </summary>
public class FkResolutionTests {
    private sealed class Fixture : IDisposable {
        public string Root { get; }
        public string DbPath => Path.Combine(Root, "test.db");
        public string YbindPath => Path.Combine(Root, "ybind.yaml");
        public string DataDir => Path.Combine(Root, "data");
        public string ParentsPath =>
            Path.Combine(DataDir, "parents.ybds.yaml");
        public string ChildrenPath =>
            Path.Combine(DataDir, "children.ybds.yaml");

        public Fixture() {
            Root = Path.Combine(
                Path.GetTempPath(), "yamlbaoth-tests", $"{Guid.NewGuid():N}");
            Directory.CreateDirectory(Root);
        }

        public void CreateDb() {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE main.parents (id INTEGER PRIMARY KEY, label TEXT);"
                + "CREATE TABLE main.children "
                + "(id INTEGER PRIMARY KEY, parent_id INTEGER,"
                + " parent_name TEXT, name TEXT)";
            cmd.ExecuteNonQuery();
        }

        public void Seed() {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO main.parents (id, label) VALUES ($i, $l);"
                + "INSERT INTO main.children "
                + "  (id, parent_id, parent_name, name) VALUES "
                + "  ($i, $pid, $pn, $n)";
            cmd.Parameters.AddWithValue("$i", 1);
            cmd.Parameters.AddWithValue("$l", "alpha");
            cmd.Parameters.AddWithValue("$pid", 1);
            cmd.Parameters.AddWithValue("$pn", "alpha");
            cmd.Parameters.AddWithValue("$n", "child-a");
            cmd.ExecuteNonQuery();
            using var cmd2 = conn.CreateCommand();
            cmd2.CommandText =
                "INSERT INTO main.parents (id, label) VALUES ($i, $l);"
                + "INSERT INTO main.children "
                + "  (id, parent_id, parent_name, name) VALUES "
                + "  ($i, $pid, $pn, $n)";
            cmd2.Parameters.AddWithValue("$i", 2);
            cmd2.Parameters.AddWithValue("$l", "beta");
            cmd2.Parameters.AddWithValue("$pid", 2);
            cmd2.Parameters.AddWithValue("$pn", "beta");
            cmd2.Parameters.AddWithValue("$n", "child-b");
            cmd2.ExecuteNonQuery();
        }

        public void WriteYbind() {
            File.WriteAllText(YbindPath,
                "yamlbaoth-version: 1.0.0\n"
                + "data-tree-directory-path: data\n"
                + "layers:\n"
                + "  - name: test\n"
                + "    tables:\n"
                + "      - table: main.parents\n"
                + "        name: parents\n"
                + "        do-insert: true\n"
                + "        do-update: true\n"
                + "        do-delete: true\n"
                + "        fields:\n"
                + "          - name: id\n"
                + "            column: id\n"
                + "            is-primary: true\n"
                + "            is-row-name: true\n"
                + "          - name: label\n"
                + "            column: label\n"
                + "            is-row-name: true\n"
                + "      - table: main.children\n"
                + "        name: children\n"
                + "        do-insert: true\n"
                + "        do-update: true\n"
                + "        do-delete: true\n"
                + "        fields:\n"
                + "          - name: id\n"
                + "            column: id\n"
                + "            is-primary: true\n"
                + "          - name: parent\n"
                + "            foreign-key:\n"
                + "              table-name: parents\n"
                + "              relation:\n"
                + "                from: [parent_id, parent_name]\n"
                + "                to: [id, label]\n"
                + "          - name: parent_id\n"
                + "            column: parent_id\n"
                + "          - name: parent_name\n"
                + "            column: parent_name\n"
                + "          - name: name\n"
                + "            column: name\n"
                + "database:\n"
                + "  provider: sqlite\n"
                + $"  connection-string: \"Data Source={DbPath}\"\n"
                + "  strategy: InMemoryMerge\n");
        }

        public static YbindTable ParentsTable()
            => new() {
                Table = "main.parents",
                Name = "parents",
                DoInsert = true,
                DoUpdate = true,
                DoDelete = true,
                Fields = new[] {
                    new YbindField {
                        Name = "id", Column = "id",
                        IsPrimary = true, IsRowName = true,
                    },
                    new YbindField {
                        Name = "label", Column = "label", IsRowName = true,
                    },
                },
            };

        public static YbindTable ChildrenTable()
            => new() {
                Table = "main.children",
                Name = "children",
                DoInsert = true,
                DoUpdate = true,
                DoDelete = true,
                Fields = new[] {
                    new YbindField {
                        Name = "id", Column = "id", IsPrimary = true,
                    },
                    new YbindField {
                        Name = "parent_id", Column = "parent_id",
                    },
                    new YbindField {
                        Name = "parent_name", Column = "parent_name",
                    },
                    new YbindField {
                        Name = "name", Column = "name",
                    },
                },
            };

        public void Dispose() {
            try {
                Directory.Delete(Root, true);
            } catch (IOException) {
            }
        }
    }

    [Fact]
    public void Export_FkField_IsRowName_AndThisColumnsOmitted() {
        using var fx = new Fixture();
        fx.CreateDb();
        fx.Seed();
        fx.WriteYbind();

        Exporter.Export(Ybind.Build(fx.YbindPath));

        File.Exists(fx.ChildrenPath).Should().BeTrue();
        var children = DataTreeReader.ReadDatasetFile(
            fx.ChildrenPath, Fixture.ChildrenTable());
        children.Should().HaveCount(2);
        // The reference columns are omitted from the data tree...
        children[0].Values.Keys.Should().NotContain("parent_id");
        children[0].Values.Keys.Should().NotContain("parent_name");
        // ...and replaced by the row-name mapping under the FK field.
        children[0]["parent"].Should()
            .BeOfType<Dictionary<string, object?>>();
        var rowName = (Dictionary<string, object?>)children[0]["parent"]!;
        rowName.Should().BeEquivalentTo(
            new Dictionary<string, object?> { ["id"] = 1L, ["label"] = "alpha" });
    }

    [Fact]
    public void Deploy_FkRowName_ResolvesToThisColumns() {
        using var fx = new Fixture();
        fx.CreateDb();
        fx.Seed();
        fx.WriteYbind();

        // Export from the seeded database, then clear it and deploy the data
        // tree back.
        var ybind = Ybind.Build(fx.YbindPath);
        Exporter.Export(ybind);

        using var conn = new SqliteConnection($"Data Source={fx.DbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText =
            "DELETE FROM main.children; DELETE FROM main.parents";
        cmd.ExecuteNonQuery();
        conn.Close();

        Deployer.Deploy(ybind);

        using var verify = new SqliteConnection($"Data Source={fx.DbPath}");
        verify.Open();
        using var vcmd = verify.CreateCommand();
        vcmd.CommandText =
            "SELECT parent_id, parent_name FROM main.children "
            + "WHERE id = $id ORDER BY id";
        vcmd.Parameters.AddWithValue("$id", 1);
        using var reader = vcmd.ExecuteReader();
        reader.Read().Should().BeTrue();
        reader.GetInt32(0).Should().Be(1);
        reader.GetString(1).Should().Be("alpha");
    }
}
