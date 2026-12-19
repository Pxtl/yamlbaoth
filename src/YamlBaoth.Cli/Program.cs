using System.CommandLine;
using YamlBaoth;
using YamlBaoth.Deployment;

namespace YamlBaoth.Cli;

public static class Program {
    public static int Main(string[] args) {
        var root = new RootCommand("deploy and export YAML data to a SQLite database");

        var deployYbind = new Option<string>(
            "--ybind",
            new[] { "-y" }) {
            Description = "path to the ybind file",
        };
        deployYbind.Required = true;
        var deployConnectionString = new Option<string>(
            "--connection-string",
            Array.Empty<string>()) {
            Description = "override the ybind's database connection string",
        };
        var deployDryRun = new Option<bool>(
            "--dry-run",
            Array.Empty<string>()) {
            Description = "report the changes without touching the database",
        };

        var exportYbind = new Option<string>(
            "--ybind",
            new[] { "-y" }) {
            Description = "path to the ybind file",
        };
        exportYbind.Required = true;
        var exportConnectionString = new Option<string>(
            "--connection-string",
            Array.Empty<string>()) {
            Description = "override the ybind's database connection string",
        };

        var deploy = new Command("deploy", "merge the data tree into the database");
        deploy.Add(deployYbind);
        deploy.Add(deployConnectionString);
        deploy.Add(deployDryRun);

        var export = new Command("export", "write the database into the data tree");
        export.Add(exportYbind);
        export.Add(exportConnectionString);

        root.Add(deploy);
        root.Add(export);

        var result = root.Parse(args, new ParserConfiguration());
        if (result.Errors.Count > 0) {
            foreach (var error in result.Errors) {
                Console.Error.WriteLine(error.Message);
            }
            return 1;
        }

        switch (result.CommandResult.Command.Name) {
            case "deploy": {
                    var ybindPath = result.GetValue<string>(deployYbind);
                    if (ybindPath is null) {
                        Console.Error.WriteLine("error: --ybind is required");
                        return 1;
                    }
                    var connectionString =
                        result.GetValue<string>(deployConnectionString);
                    var isDryRun = result.GetValue<bool>(deployDryRun);
                    try {
                        var report = Deployer.Deploy(
                            ybindPath,
                            connectionString,
                            isDryRun);
                        foreach (var table in report.Tables) {
                            Console.WriteLine(
                                $"  {table.TableName}: " +
                                $"inserted {table.Inserts}, " +
                                $"updated {table.Updates}, " +
                                $"deleted {table.Deletes}");
                        }
                        return 0;
                    } catch (YamlBaothException ex) {
                        Console.Error.WriteLine($"error: {ex.Message}");
                        return 1;
                    } catch (Exception ex) {
                        Console.Error.WriteLine($"error: {ex.Message}");
                        return 1;
                    }
                }
            case "export": {
                    var ybindPath = result.GetValue<string>(exportYbind);
                    if (ybindPath is null) {
                        Console.Error.WriteLine("error: --ybind is required");
                        return 1;
                    }
                    var connectionString =
                        result.GetValue<string>(exportConnectionString);
                    try {
                        Exporter.Export(ybindPath, connectionString);
                        return 0;
                    } catch (YamlBaothException ex) {
                        Console.Error.WriteLine($"error: {ex.Message}");
                        return 1;
                    } catch (Exception ex) {
                        Console.Error.WriteLine($"error: {ex.Message}");
                        return 1;
                    }
                }
            default:
                PrintUsage();
                return 0;
        }
    }

    private static void PrintUsage() {
        Console.WriteLine("yamlbaoth - deploy and export YAML data to a " +
            "SQLite database");
        Console.WriteLine();
        Console.WriteLine("usage:");
        Console.WriteLine(
            "  yamlbaoth deploy --ybind <path> " +
            "[--connection-string <cs>] [--dry-run]");
        Console.WriteLine(
            "  yamlbaoth export --ybind <path> [--connection-string <cs>]");
    }
}
