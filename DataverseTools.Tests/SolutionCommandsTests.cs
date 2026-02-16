using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Solution;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

public class SolutionCommandsTests
{
    [Fact]
    public async Task ListSolution_Success_PrintsSolutions()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            ListHandler = (_, _) => Task.FromResult<IReadOnlyCollection<SolutionSummary>>(
            [
                new SolutionSummary(Guid.NewGuid(), "contoso_core", "Contoso Core", "1.0.0.0", false, true),
                new SolutionSummary(Guid.NewGuid(), "contoso_sales", "Contoso Sales", "2.3.0.1", true, true)
            ])
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ListSolutionCommand(operations));

        var exitCode = await runtime.ExecuteAsync("List-Solution", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("contoso_core", text);
        Assert.Contains("contoso_sales", text);
    }

    [Fact]
    public async Task ListSolution_Failure_WhenOperationsThrow_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            ListHandler = (_, _) => throw new InvalidOperationException("list failed")
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ListSolutionCommand(operations));

        var exitCode = await runtime.ExecuteAsync("List-Solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: list failed", output.ToString());
    }

    [Fact]
    public async Task GetSolution_Success_PrintsDetails()
    {
        var output = new StringWriter();
        var solutionId = Guid.NewGuid();
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(solutionId, uniqueName, "Contoso Core", "1.0.0.0", false, true))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetSolutionCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Get-Solution -UniqueName contoso_core", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains($"SolutionId: {solutionId}", text);
        Assert.Contains("UniqueName: contoso_core", text);
    }

    [Fact]
    public async Task GetSolution_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetSolutionCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Get-Solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Get-Solution -UniqueName <name>", output.ToString());
    }

    [Fact]
    public async Task GetSolution_NotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, _, _) => Task.FromResult<SolutionSummary?>(null)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GetSolutionCommand(operations));

        var exitCode = await runtime.ExecuteAsync("Get-Solution -UniqueName missing_solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Solution 'missing_solution' not found.", output.ToString());
    }

    [Fact]
    public async Task ExportSolution_Success_WritesPackageToPath()
    {
        var output = new StringWriter();
        var packageBytes = new byte[] { 1, 2, 3, 4, 5 };
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(packageBytes)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionCommand(operations));
        var outputPath = Path.Combine(Path.GetTempPath(), $"dvt-export-{Guid.NewGuid():N}.zip");

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Export-Solution -UniqueName contoso_core -Path \"{outputPath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(outputPath));
            Assert.Equal(packageBytes, await File.ReadAllBytesAsync(outputPath));
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    [Fact]
    public async Task ExportSolution_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Export-Solution -UniqueName contoso_core", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Export-Solution -UniqueName <name> -Path <zipPath>", output.ToString());
    }

    [Fact]
    public async Task ExportSolution_Failure_WhenExportThrows_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => throw new InvalidOperationException("export failed")
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionCommand(operations));
        var outputPath = Path.Combine(Path.GetTempPath(), $"dvt-export-{Guid.NewGuid():N}.zip");

        var exitCode = await runtime.ExecuteAsync($"Export-Solution -UniqueName contoso_core -Path \"{outputPath}\"", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Command failed: export failed", output.ToString());
    }

    [Fact]
    public async Task ImportSolution_Success_ImportsPackage()
    {
        var output = new StringWriter();
        byte[]? importedPackage = null;
        var operations = new FakeSolutionCommandOperations
        {
            ImportHandler = (_, package, _, _, _, _) =>
            {
                importedPackage = package;
                return Task.CompletedTask;
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ImportSolutionCommand(operations));
        var packagePath = Path.Combine(Path.GetTempPath(), $"dvt-import-{Guid.NewGuid():N}.zip");
        await File.WriteAllBytesAsync(packagePath, [9, 8, 7]);

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Import-Solution -Path \"{packagePath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Equal(new byte[] { 9, 8, 7 }, importedPackage);
        }
        finally
        {
            if (File.Exists(packagePath))
            {
                File.Delete(packagePath);
            }
        }
    }

    [Fact]
    public async Task ImportSolution_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ImportSolutionCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Import-Solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Import-Solution -Path <zipPath>", output.ToString());
    }

    [Fact]
    public async Task ImportSolution_Failure_WhenPackageFileMissing_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ImportSolutionCommand(operations));
        var missingPath = Path.Combine(Path.GetTempPath(), $"dvt-missing-{Guid.NewGuid():N}.zip");

        var exitCode = await runtime.ExecuteAsync($"Import-Solution -Path \"{missingPath}\"", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains($"File '{missingPath}' not found.", output.ToString());
    }

    [Fact]
    public async Task DeploySolution_Success_ExportsAndImports()
    {
        var output = new StringWriter();
        var exportedPackage = new byte[] { 4, 2, 1 };
        byte[]? importedPackage = null;

        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(exportedPackage),
            ImportHandler = (_, package, _, _, _, _) =>
            {
                importedPackage = package;
                return Task.CompletedTask;
            }
        };

        var runtime = CreateRuntimeWithEnvironmentNames(output, new DeploySolutionCommand(operations), "src", "dst");

        var exitCode = await runtime.ExecuteAsync("Deploy-Solution -UniqueName contoso_core -Source src -Destination dst", CancellationToken.None);

        Assert.Equal(0, exitCode);
        Assert.Equal(exportedPackage, importedPackage);
        Assert.Contains("Solution deployed: contoso_core (src -> dst)", output.ToString());
    }

    [Fact]
    public async Task DeploySolution_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithEnvironmentNames(output, new DeploySolutionCommand(new FakeSolutionCommandOperations()), "src", "dst");

        var exitCode = await runtime.ExecuteAsync("Deploy-Solution -UniqueName contoso_core -Source src", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Deploy-Solution -UniqueName <name> -Source <sourceEnv> -Destination <destinationEnv>", output.ToString());
    }

    [Fact]
    public async Task DeploySolution_Failure_WhenSourceAndDestinationAreSame_ReturnsOne()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithEnvironmentNames(output, new DeploySolutionCommand(new FakeSolutionCommandOperations()), "dev");

        var exitCode = await runtime.ExecuteAsync("Deploy-Solution -UniqueName contoso_core -Source dev -Destination dev", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Source and destination environments must be different.", output.ToString());
    }

    private static CommandRuntime CreateRuntimeWithActiveEnvironment(TextWriter output, IToolCommand command)
    {
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    Url = "https://dev.crm.dynamics.com"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment("dev");

        return CreateRuntime(configuration, session, output, command);
    }

    private static CommandRuntime CreateRuntimeWithEnvironmentNames(TextWriter output, IToolCommand command, params string[] environmentNames)
    {
        var configuration = new ToolsConfiguration();
        foreach (var environmentName in environmentNames)
        {
            configuration.Environments.Add(new EnvironmentDefinition
            {
                Name = environmentName,
                Url = $"https://{environmentName}.crm.dynamics.com"
            });
        }

        var session = new EnvironmentSession();
        return CreateRuntime(configuration, session, output, command);
    }

    private static CommandRuntime CreateRuntime(
        ToolsConfiguration configuration,
        EnvironmentSession session,
        TextWriter output,
        IToolCommand command)
    {
        var runtime = new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new FakeConnectionFactory(),
            new EarlyBoundInspector(),
            output);

        runtime.RegisterModule(new SingleCommandModule(command));
        return runtime;
    }

    private sealed class SingleCommandModule(IToolCommand command) : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands()
        {
            yield return command;
        }
    }

    private sealed class FakeConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            return Task.FromResult<ServiceClient>(null!);
        }
    }

    private sealed class FakeSolutionCommandOperations : ISolutionCommandOperations
    {
        public Func<ServiceClient, CancellationToken, Task<IReadOnlyCollection<SolutionSummary>>>? ListHandler { get; init; }
        public Func<ServiceClient, string, CancellationToken, Task<SolutionSummary?>>? GetHandler { get; init; }
        public Func<ServiceClient, string, bool, CancellationToken, Task<byte[]>>? ExportHandler { get; init; }
        public Func<ServiceClient, byte[], bool, bool, bool, CancellationToken, Task>? ImportHandler { get; init; }

        public Task<IReadOnlyCollection<SolutionSummary>> ListSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken)
        {
            if (ListHandler is null)
            {
                return Task.FromResult<IReadOnlyCollection<SolutionSummary>>([]);
            }

            return ListHandler(connection, cancellationToken);
        }

        public Task<SolutionSummary?> GetSolutionAsync(ServiceClient connection, string uniqueName, CancellationToken cancellationToken)
        {
            if (GetHandler is null)
            {
                return Task.FromResult<SolutionSummary?>(null);
            }

            return GetHandler(connection, uniqueName, cancellationToken);
        }

        public Task<byte[]> ExportSolutionAsync(ServiceClient connection, string uniqueName, bool managed, CancellationToken cancellationToken)
        {
            if (ExportHandler is null)
            {
                return Task.FromResult(Array.Empty<byte>());
            }

            return ExportHandler(connection, uniqueName, managed, cancellationToken);
        }

        public Task ImportSolutionAsync(
            ServiceClient connection,
            byte[] package,
            bool overwriteUnmanagedCustomizations,
            bool publishWorkflows,
            bool holdingSolution,
            CancellationToken cancellationToken)
        {
            if (ImportHandler is null)
            {
                return Task.CompletedTask;
            }

            return ImportHandler(
                connection,
                package,
                overwriteUnmanagedCustomizations,
                publishWorkflows,
                holdingSolution,
                cancellationToken);
        }
    }

    private sealed class InMemoryConfigurationStore(ToolsConfiguration configuration) : IConfigurationStore
    {
        public Task<ToolsConfiguration> LoadAsync(CancellationToken cancellationToken)
        {
            return Task.FromResult(configuration);
        }

        public Task SaveAsync(ToolsConfiguration configuration, CancellationToken cancellationToken)
        {
            return Task.CompletedTask;
        }
    }
}
