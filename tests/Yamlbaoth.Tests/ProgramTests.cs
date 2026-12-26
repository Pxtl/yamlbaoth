using Microsoft.Data.Sqlite;
using Yamlbaoth.Cli;

namespace Yamlbaoth.Tests;

public class ProgramTests {
    private sealed class Fixture : IDisposable {
        public string Root { get; }
        public string DbPath => Path.Combine(Root, "test.db");
        public string YbindPath => Path.Combine(Root, "ybind.yaml");
        public string DataDir => Path.Combine(Root, "data");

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

        public void WriteYbind() {
            File.WriteAllText(YbindPath,
                "yamlbaoth-version: 1.0.0\n"
                + "data-tree-directory-path: data\n"
                + "layers:\n"
                + "  - name: test\n"
                + "    tables:\n"
                + "      - table: main.items\n"
                + "        name: items\n"
                + "        do-insert: true\n"
                + "        do-update: true\n"
                + "        do-delete: true\n"
                + "        fields:\n"
                + "          - name: id\n"
                + "            column: id\n"
                + "            is-primary: true\n"
                + "          - name: label\n"
                + "            column: label\n"
                + "database:\n"
                + "  provider: sqlite\n"
                + $"  connection-string: \"Data Source={DbPath}\"\n"
                + "  strategy: InMemoryMerge\n");
        }

        public void WriteData(string yaml) {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(
                Path.Combine(DataDir, "items.ybds.yaml"),
                yaml);
        }

        public int CountRows() {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM main.items";
            return (int)(long)cmd.ExecuteScalar()!;
        }

        public void Dispose() {
            try {
                Directory.Delete(Root, true);
            } catch (IOException) {
            }
        }
    }

    private const string TwoRows =
        "- id: 1\n"
        + "  label: \"alpha\"\n"
        + "- id: 2\n"
        + "  label: \"beta\"\n";

    [Fact]
    public void Main_Deploy_ReturnsZeroAndDeploys() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        fx.WriteData(TwoRows);

        var exitCode = Program.Main(
            new[] { "deploy", "--ybind", fx.YbindPath });

        exitCode.Should().Be(0);
        fx.CountRows().Should().Be(2);
    }

    [Fact]
    public void Main_Deploy_DryRun_ReturnsZeroAndMakesNoChanges() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        fx.WriteData(TwoRows);

        var exitCode = Program.Main(
            new[] { "deploy", "--ybind", fx.YbindPath, "--dry-run" });

        exitCode.Should().Be(0);
        fx.CountRows().Should().Be(0);
    }

    [Fact]
    public void Main_Deploy_ConnectionStringOverride_DeploysToOverride() {
        using var fx = new Fixture();
        var otherDb = Path.Combine(fx.Root, "other.db");
        using (var conn = new SqliteConnection($"Data Source={otherDb}")) {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "CREATE TABLE main.items "
                + "(id INTEGER PRIMARY KEY, label TEXT)";
            cmd.ExecuteNonQuery();
        }
        fx.WriteYbind();
        fx.WriteData(TwoRows);

        var exitCode = Program.Main(new[] {
            "deploy",
            "--ybind", fx.YbindPath,
            "--connection-string", $"Data Source={otherDb}",
        });

        exitCode.Should().Be(0);
        using (var conn = new SqliteConnection($"Data Source={otherDb}")) {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM main.items";
            Convert.ToInt64(cmd.ExecuteScalar()).Should().Be(2);
        }
    }

    [Fact]
    public void Main_Deploy_MissingYbindFlag_ReturnsOne() {
        var exitCode = Program.Main(new[] { "deploy" });
        exitCode.Should().Be(1);
    }

    [Fact]
    public void Main_Deploy_NonexistentYbind_ReturnsOne() {
        var exitCode = Program.Main(new[] {
            "deploy",
            "--ybind",
            Path.Combine(
                Path.GetTempPath(),
                $"no-such-ybind-{Guid.NewGuid():N}.yaml"),
        });
        exitCode.Should().Be(1);
    }

    [Fact]
    public void Main_Export_ReturnsZeroAndExports() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        using (var conn = new SqliteConnection($"Data Source={fx.DbPath}")) {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                "INSERT INTO main.items (id, label) VALUES (2, 'beta'), (1, 'alpha')";
            cmd.ExecuteNonQuery();
        }
        fx.WriteYbind();

        var exitCode = Program.Main(
            new[] { "export", "--ybind", fx.YbindPath });

        exitCode.Should().Be(0);
        File.Exists(Path.Combine(fx.DataDir, "items.ybds.yaml")).Should()
            .BeTrue();
    }

    [Fact]
    public void Main_UnknownCommand_ReturnsOne() {
        var exitCode = Program.Main(new[] { "frobnicate" });
        exitCode.Should().Be(1);
    }

    [Fact]
    public void Main_NoArgs_ReturnsOne() {
        var exitCode = Program.Main(Array.Empty<string>());
        exitCode.Should().Be(1);
    }
}
