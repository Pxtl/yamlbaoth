using System.Text;
using Microsoft.Data.Sqlite;

namespace Yamlbaoth.Tests;

public class DeployerTests {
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

        public void InsertRow(
            int id, string? label,
            string pkColumn = "id", string labelColumn = "label") {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText =
                $"INSERT INTO main.items ({pkColumn}, {labelColumn}) "
                + "VALUES ($id, $label)";
            cmd.Parameters.AddWithValue("$id", id);
            cmd.Parameters.AddWithValue(
                "$label", label is null ? (object)DBNull.Value : label);
            cmd.ExecuteNonQuery();
        }

        public void WriteYbind(
            string doInsert = "true",
            string doUpdate = "true",
            string doDelete = "true",
            string? labelType = null,
            string? labelNullable = null,
            string strategy = "InMemoryMerge",
            string pkColumn = "id", string labelColumn = "label") {
            File.WriteAllText(YbindPath,
                "yamlbaoth-version: 1.0.0\n"
                + "data-tree-directory-path: data\n"
                + "layers:\n"
                + "  - name: test\n"
                + "    tables:\n"
                + "      - table: main.items\n"
                + "        name: items\n"
                + $"        do-insert: {doInsert}\n"
                + $"        do-update: {doUpdate}\n"
                + $"        do-delete: {doDelete}\n"
                + "        fields:\n"
                + "          - name: id\n"
                + $"            column: {pkColumn}\n"
                + "            is-primary: true\n"
                + "          - name: label\n"
                + $"            column: {labelColumn}\n"
                + (labelType is null
                    ? ""
                    : $"            type: {labelType}\n")
                + (labelNullable is null
                    ? ""
                    : $"            nullable: {labelNullable}\n")
                + "database:\n"
                + "  provider: sqlite\n"
                + $"  connection-string: \"Data Source={DbPath}\"\n"
                + $"  strategy: {strategy}\n");
        }

        public void WriteData(string yaml) {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(
                Path.Combine(DataDir, "items.ybds.yaml"),
                yaml);
        }

        public IReadOnlyList<(long Id, string? Label)> ReadDb(
            string pkColumn = "id", string labelColumn = "label") {
            using var conn = new SqliteConnection($"Data Source={DbPath}");
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"SELECT {pkColumn}, {labelColumn} "
                + $"FROM main.items ORDER BY {pkColumn}";
            using var reader = cmd.ExecuteReader();
            var rows = new List<(long, string?)>();
            while (reader.Read()) {
                rows.Add((
                    reader.GetInt64(0),
                    reader.IsDBNull(1) ? null : reader.GetString(1)));
            }
            return rows;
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

    private const string OneRow =
        "- id: 1\n"
        + "  label: \"alpha\"\n";

    private const string ThreeRows =
        "- id: 1\n"
        + "  label: \"alpha\"\n"
        + "- id: 2\n"
        + "  label: \"beta\"\n"
        + "- id: 3\n"
        + "  label: \"gamma\"\n";

    // 2000 rows x 2 columns = 4000 bound parameters, over SQLite's
    // per-statement max (999), so the bulk insert must be chunked.
    [Fact]
    public void Deploy_InMemoryMerge_Chunks_Large_Inserts() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        const int n = 2000;
        var sb = new StringBuilder();
        for (var i = 1; i <= n; i++) {
            sb.Append($"- id: {i}\n  label: \"r{i}\"\n");
        }
        fx.WriteData(sb.ToString());

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(n);
        fx.ReadDb().Should().HaveCount(n);
    }

    // 2000 rows x 1 primary key = 2000 bound parameters (> 999), so the bulk
    // delete must be chunked.
    [Fact]
    public void Deploy_InMemoryMerge_Chunks_Large_Deletes() {
        using var fx = new Fixture();
        const int n = 2000;
        using (var conn = new SqliteConnection($"Data Source={fx.DbPath}")) {
            conn.Open();
            using (var cmd = conn.CreateCommand()) {
                cmd.CommandText =
                    "CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)";
                cmd.ExecuteNonQuery();
            }
            using (var cmd = conn.CreateCommand()) {
                cmd.CommandText =
                    "WITH RECURSIVE r(n) AS (SELECT 1 UNION ALL SELECT n + 1 "
                    + "FROM r WHERE n < 2000) "
                    + "INSERT INTO main.items (id, label) SELECT n, 'r' || n FROM r";
                cmd.ExecuteNonQuery();
            }
        }
        fx.WriteYbind();
        fx.WriteData("");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Deletes.Should().Be(n);
        fx.ReadDb().Should().HaveCount(0);
    }

    [Fact]
    public void Deploy_InsertsNewRows() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        fx.WriteData(TwoRows);

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables.Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new {
                TableName = "items",
                Inserts = 2,
                Updates = 0,
                Deletes = 0,
            });
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "beta"),
        });
    }

    [Fact]
    public void Deploy_UpdatesChangedRowsOnly() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "stale");
        fx.WriteYbind();
        fx.WriteData(TwoRows);

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(0);
        result.Tables[0].Updates.Should().Be(1);
        result.Tables[0].Deletes.Should().Be(0);
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "beta"),
        });
    }

    [Fact]
    public void Deploy_BulkUpdatesMultipleRows() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "stale-a");
        fx.InsertRow(2, "stale-b");
        fx.InsertRow(3, "stale-c");
        fx.WriteYbind();
        fx.WriteData(ThreeRows);

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(0);
        result.Tables[0].Updates.Should().Be(3);
        result.Tables[0].Deletes.Should().Be(0);
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "beta"),
            (Id: 3L, Label: "gamma"),
        });
    }

    [Fact]
    public void Deploy_DeletesExtraRows() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "beta");
        fx.InsertRow(3, "stale");
        fx.WriteYbind();
        fx.WriteData(OneRow);

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Deletes.Should().Be(2);
        fx.ReadDb().Should().BeEquivalentTo(
            new[] { (Id: 1L, Label: "alpha") });
    }

    [Fact]
    public void Deploy_DryRun_MakesNoChanges() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "stale");
        fx.InsertRow(2, "beta");
        fx.InsertRow(4, "stale");
        fx.WriteYbind();
        fx.WriteData(ThreeRows);

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath), isDryRun: true);

        result.Tables[0].Should().BeEquivalentTo(new {
            TableName = "items",
            Inserts = 1,
            Updates = 1,
            Deletes = 1,
        });
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "stale"),
            (Id: 2L, Label: "beta"),
            (Id: 4L, Label: "stale"),
        });
    }

    [Fact]
    public void Deploy_DoInsertFalse_NewRow_Skips() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(doInsert: "false");
        fx.WriteData(OneRow);

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().NotThrow();
        fx.ReadDb().Should().BeEmpty();
    }

    [Fact]
    public void Deploy_DoUpdateFalse_ChangedRow_Skips() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "stale");
        fx.WriteYbind(doUpdate: "false");
        fx.WriteData(OneRow);

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().NotThrow();
        fx.ReadDb().Should().BeEquivalentTo(
            new[] { (Id: 1L, Label: "stale") });
    }

    [Fact]
    public void Deploy_DoDeleteFalse_ExtraRow_Skips() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "stale");
        fx.WriteYbind(doDelete: "false");
        fx.WriteData(OneRow);

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().NotThrow();
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "stale"),
        });
    }

    [Fact]
    public void Deploy_MissingTable_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.other (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        fx.WriteData(OneRow);

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*not found in the database*");
    }

    [Fact]
    public void Deploy_MissingDataFile_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*no dataset file*");
    }

    [Fact]
    public void Deploy_MissingColumn_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY)");
        fx.WriteYbind();
        fx.WriteData(OneRow);

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*label*");
    }

    [Fact]
    public void Deploy_AfterDeploy_IsIdempotent() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind();
        fx.WriteData(TwoRows);
        Deployer.Deploy(Ybind.Build(fx.YbindPath));

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath), isDryRun: true);

        result.Tables[0].Should().BeEquivalentTo(new {
            TableName = "items",
            Inserts = 0,
            Updates = 0,
            Deletes = 0,
        });
    }

    [Fact]
    public void Deploy_CompositePrimaryKey_Merges() {
        using var fx = new Fixture();
        fx.CreateDb(
            "CREATE TABLE main.pairs ("
            + "a TEXT NOT NULL, b INTEGER NOT NULL, "
            + "PRIMARY KEY (a, b))");
        File.WriteAllText(fx.YbindPath,
            "yamlbaoth-version: 1.0.0\n"
            + "data-tree-directory-path: data\n"
            + "layers:\n"
            + "  - name: test\n"
            + "    tables:\n"
            + "      - table: main.pairs\n"
            + "        name: pairs\n"
            + "        do-insert: true\n"
            + "        do-update: true\n"
            + "        do-delete: true\n"
            + "        fields:\n"
            + "          - name: a\n"
            + "            column: a\n"
            + "            is-primary: true\n"
            + "          - name: b\n"
            + "            column: b\n"
            + "            is-primary: true\n"
            + "database:\n"
            + "  provider: sqlite\n"
            + $"  connection-string: \"Data Source={fx.DbPath}\"\n"
            + "  strategy: InMemoryMerge\n");
        Directory.CreateDirectory(fx.DataDir);
        File.WriteAllText(
            Path.Combine(fx.DataDir, "pairs.ybds.yaml"),
            "- a: \"x\"\n"
            + "  b: 1\n"
            + "- a: \"y\"\n"
            + "  b: 2\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(2);
        using var conn = new SqliteConnection($"Data Source={fx.DbPath}");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT a, b FROM main.pairs ORDER BY a";
        using var reader = cmd.ExecuteReader();
        var rows = new List<(string A, long B)>();
        while (reader.Read()) {
            rows.Add((A: reader.GetString(0), B: reader.GetInt64(1)));
        }
        rows.Should().BeEquivalentTo(new[] {
            (A: "x", B: 1L),
            (A: "y", B: 2L),
        });
    }

    [Fact]
    public void Deploy_MultiLayer_DeploysInOrder() {
        using var fx = new Fixture();
        fx.CreateDb(
            "CREATE TABLE main.base (id INTEGER PRIMARY KEY, label TEXT);\n"
            + "CREATE TABLE main.seed (id INTEGER PRIMARY KEY, label TEXT)");
        File.WriteAllText(fx.YbindPath,
            "yamlbaoth-version: 1.0.0\n"
            + "data-tree-directory-path: data\n"
            + "layers:\n"
            + "  - name: base\n"
            + "    is-directory: true\n"
            + "    tables:\n"
            + "      - table: main.base\n"
            + "        name: base\n"
            + "        do-insert: true\n"
            + "        do-update: true\n"
            + "        do-delete: true\n"
            + "        fields:\n"
            + "          - name: id\n"
            + "            column: id\n"
            + "            is-primary: true\n"
            + "          - name: label\n"
            + "            column: label\n"
            + "  - name: seed\n"
            + "    is-directory: true\n"
            + "    depends-on:\n"
            + "      - base\n"
            + "    tables:\n"
            + "      - table: main.seed\n"
            + "        name: seed\n"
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
            + $"  connection-string: \"Data Source={fx.DbPath}\"\n"
            + "  strategy: InMemoryMerge\n");
        var baseDir = Path.Combine(fx.DataDir, "base");
        Directory.CreateDirectory(baseDir);
        File.WriteAllText(
            Path.Combine(baseDir, "base.ybds.yaml"),
            "- id: 1\n  label: \"base-row\"\n");
        var seedDir = Path.Combine(fx.DataDir, "seed");
        Directory.CreateDirectory(seedDir);
        File.WriteAllText(
            Path.Combine(seedDir, "seed.ybds.yaml"),
            "- id: 1\n  label: \"seed-row\"\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables.Should().HaveCount(2);
        result.Tables[0].TableName.Should().Be("base");
        result.Tables[0].Inserts.Should().Be(1);
        result.Tables[1].TableName.Should().Be("seed");
        result.Tables[1].Inserts.Should().Be(1);
    }

    [Fact]
    public void Deploy_TypeConstraintSatisfied_DoesNotThrow() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelType: "string");
        fx.WriteData("- id: 1\n  label: \"alpha\"\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables.Should().ContainSingle();
    }

    [Fact]
    public void Deploy_TypeConstraintViolated_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelType: "integer");
        fx.WriteData("- id: 1\n  label: \"not-a-number\"\n");

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*label*declared as 'integer'*");
    }

    [Fact]
    public void Deploy_UuidTypeConstraintSatisfied_DoesNotThrow() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelType: "uuid");
        fx.WriteData(
            "- id: 1\n"
            + "  label: \"00000000-0000-0000-0000-000000000000\"\n");

        Deployer.Deploy(Ybind.Build(fx.YbindPath));
    }

    [Fact]
    public void Deploy_UuidTypeConstraintViolated_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelType: "uuid");
        fx.WriteData("- id: 1\n  label: \"not-a-uuid\"\n");

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*label*declared as 'uuid'*");
    }

    [Fact]
    public void Deploy_NullableTrue_NullValue_DoesNotThrow() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelNullable: "true");
        fx.WriteData("- id: 1\n  label: null\n");

        Deployer.Deploy(Ybind.Build(fx.YbindPath));

        fx.ReadDb().Should().ContainSingle()
            .Which.Label.Should().BeNull();
    }

    [Fact]
    public void Deploy_NullityConstraintViolated_Throws() {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(labelNullable: "false");
        fx.WriteData("- id: 1\n  label: null\n");

        var action = () => Deployer.Deploy(Ybind.Build(fx.YbindPath));

        action.Should().Throw<YamlbaothException>()
            .WithMessage("*label*not nullable*");
    }

    private static void AssertFullReconcile(string strategy) {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "stale-b");
        fx.InsertRow(3, "stale-c");
        fx.WriteYbind(strategy: strategy);
        fx.WriteData(
            "- id: 1\n  label: \"alpha\"\n"
            + "- id: 2\n  label: \"beta\"\n"
            + "- id: 4\n  label: \"delta\"\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(1);
        result.Tables[0].Updates.Should().Be(1);
        result.Tables[0].Deletes.Should().Be(1);
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "beta"),
            (Id: 4L, Label: "delta"),
        });
    }

    private static void AssertDryRun(string strategy) {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.InsertRow(2, "stale-b");
        fx.WriteYbind(strategy: strategy);
        fx.WriteData(
            "- id: 1\n  label: \"alpha\"\n"
            + "- id: 2\n  label: \"beta\"\n"
            + "- id: 3\n  label: \"gamma\"\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath), isDryRun: true);

        result.Tables[0].Inserts.Should().Be(1);
        result.Tables[0].Updates.Should().Be(1);
        result.Tables[0].Deletes.Should().Be(0);
        fx.ReadDb().Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "stale-b"),
        });
    }

    private static void AssertIdempotent(string strategy) {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.WriteYbind(strategy: strategy);
        fx.WriteData(
            "- id: 1\n  label: \"alpha\"\n"
            + "- id: 2\n  label: \"beta\"\n");
        Deployer.Deploy(Ybind.Build(fx.YbindPath));

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath), isDryRun: true);

        result.Tables[0].Inserts.Should().Be(0);
        result.Tables[0].Updates.Should().Be(0);
        result.Tables[0].Deletes.Should().Be(0);
    }

    [Fact]
    public void InMemoryMerge_Deploy_FullReconcile() =>
        AssertFullReconcile("InMemoryMerge");

    [Fact]
    public void RowReader_Deploy_FullReconcile() =>
        AssertFullReconcile("RowReader");

    [Fact]
    public void Merge_Deploy_FullReconcile() =>
        AssertFullReconcile("Merge");

    [Fact]
    public void RowReader_Deploy_DryRun_MakesNoChanges() =>
        AssertDryRun("RowReader");

    [Fact]
    public void Merge_Deploy_DryRun_MakesNoChanges() =>
        AssertDryRun("Merge");

    [Fact]
    public void RowReader_Deploy_AfterDeploy_IsIdempotent() =>
        AssertIdempotent("RowReader");

    [Fact]
    public void Merge_Deploy_AfterDeploy_IsIdempotent() =>
        AssertIdempotent("Merge");

    private static void AssertNullLabel(string strategy) {
        using var fx = new Fixture();
        fx.CreateDb("CREATE TABLE main.items (id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha");
        fx.WriteYbind(labelNullable: "true", strategy: strategy);
        fx.WriteData("- id: 1\n  label: null\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Updates.Should().Be(1);
        fx.ReadDb().Should().ContainSingle()
            .Which.Label.Should().BeNull();
    }

    [Fact]
    public void InMemoryMerge_Deploy_NullLabel() =>
        AssertNullLabel("InMemoryMerge");

    [Fact]
    public void RowReader_Deploy_NullLabel() =>
        AssertNullLabel("RowReader");

    [Fact]
    public void Merge_Deploy_NullLabel() =>
        AssertNullLabel("Merge");

    [Fact]
    public void RowReader_Deploy_RenamedPkColumn_FullReconcile() {
        using var fx = new Fixture();
        fx.CreateDb(
            "CREATE TABLE main.items "
            + "(item_id INTEGER PRIMARY KEY, label TEXT)");
        fx.InsertRow(1, "alpha", pkColumn: "item_id");
        fx.InsertRow(2, "stale-b", pkColumn: "item_id");
        fx.InsertRow(3, "stale-c", pkColumn: "item_id");
        fx.WriteYbind(strategy: "RowReader", pkColumn: "item_id");
        fx.WriteData(
            "- id: 1\n  label: \"alpha\"\n"
            + "- id: 2\n  label: \"beta\"\n"
            + "- id: 4\n  label: \"delta\"\n");

        var result = Deployer.Deploy(Ybind.Build(fx.YbindPath));

        result.Tables[0].Inserts.Should().Be(1);
        result.Tables[0].Updates.Should().Be(1);
        result.Tables[0].Deletes.Should().Be(1);
        fx.ReadDb(pkColumn: "item_id").Should().BeEquivalentTo(new[] {
            (Id: 1L, Label: "alpha"),
            (Id: 2L, Label: "beta"),
            (Id: 4L, Label: "delta"),
        });
    }
}
