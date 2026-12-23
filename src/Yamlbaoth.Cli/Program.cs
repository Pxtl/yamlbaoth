using System.CommandLine;
using Yamlbaoth;
using Yamlbaoth.Deployment;
using Yamlbaoth.YbindModel;

namespace Yamlbaoth.Cli;

public static class Program {
    public static int Main(string[] args) {
        var deployYbind = new Option<string>(
            "--ybind",
            new[] { "-y" }) {
            Description = "path to the ybind file",
            DefaultValueFactory = _ => "./ybind.yaml",
        };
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
            DefaultValueFactory = _ => "./ybind.yaml",
        };
        var exportConnectionString = new Option<string>(
            "--connection-string",
            Array.Empty<string>()) {
            Description = "override the ybind's database connection string",
        };

        var deploy = new Command(
            "deploy",
            "merge the data tree into the database");
        deploy.Add(deployYbind);
        deploy.Add(deployConnectionString);
        deploy.Add(deployDryRun);
        deploy.SetAction(result => Run(
            () => {
                var ybind = Ybind.Build(
                    result.GetRequiredValue(deployYbind),
                    result.GetValue(deployConnectionString));
                var report = Deployer.Deploy(
                    ybind,
                    result.GetValue(deployDryRun));
                foreach (var table in report.Tables) {
                    Console.WriteLine(
                        $"  {table.TableName}: " +
                        $"inserted {table.Inserts}, " +
                        $"updated {table.Updates}, " +
                        $"deleted {table.Deletes}");
                }
            }));

        var export = new Command(
            "export",
            "write the database into the data tree");
        export.Add(exportYbind);
        export.Add(exportConnectionString);
        export.SetAction(result => Run(
            () => {
                var ybind = Ybind.Build(
                    result.GetRequiredValue(exportYbind),
                    result.GetValue(exportConnectionString));
                Exporter.Export(ybind);
            }));

        var root = new RootCommand(
            "deploy and export YAML data to a SQLite database");
        root.Add(deploy);
        root.Add(export);
        return root.Parse(args, new ParserConfiguration())
            .Invoke(new InvocationConfiguration());
    }

    private static int Run(Action action) {
        try {
            action();
            return 0;
        } catch (YamlbaothException ex) {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        } catch (Exception ex) {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }
}
