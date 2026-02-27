using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Csv;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Tests;

public class DataverseCsvImportCommandBaseTests
{
    [Fact]
    public void Validate_MissingPath_ReturnsUsageError()
    {
        var command = new TestCsvImportCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>(),
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Usage: Import-Test -Path <csvPath>", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_SkippedRow_IsReportedInSummary()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new TestCsvImportCommand();
        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-core-import-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(csvPath, "name,accountnumber" + Environment.NewLine + "skip,");

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath,
                    ["NoBatch"] = "true"
                },
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("Skipped: 1", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(csvPath))
            {
                File.Delete(csvPath);
            }
        }
    }

    [Fact]
    public async Task ExecuteAsync_MappingFailure_ReturnsOne()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new TestCsvImportCommand();
        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-core-import-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(csvPath, "name,accountnumber" + Environment.NewLine + "fail,AC-1");

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath,
                    ["NoBatch"] = "true"
                },
                CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains("Failed to import row 2: boom", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(csvPath))
            {
                File.Delete(csvPath);
            }
        }
    }

    [Fact]
    public async Task ExecuteAsync_SubclassHelperCanUseParentCommandContextProperty()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new ContextAwareCsvImportCommand();
        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-core-import-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(csvPath, string.Empty);

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath,
                    ["HasHeader"] = "false"
                },
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("Context available during validation.", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(csvPath))
            {
                File.Delete(csvPath);
            }
        }
    }

    private static CommandContext CreateContext(TextWriter output)
    {
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment("dev");

        return new CommandContext(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new NullConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }

    private sealed class TestCsvImportCommand : DataverseCsvImportCommandBase
    {
        public override string Name => "Import-Test";
        public override string Description => "Test import command";
        public override string Usage => "Usage: Import-Test -Path <csvPath>";

        protected override Task<OrganizationRequest?> BuildImportRequestAsync(
            DataverseTools.Core.Data.ListRow row,
            bool hasHeader,
            ServiceClient serviceClient,
            CancellationToken cancellationToken)
        {
            var name = row.Get<string>("name");
            if (string.Equals(name, "skip", StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult<OrganizationRequest?>(null);
            }

            if (string.Equals(name, "fail", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("boom");
            }

            return Task.FromResult<OrganizationRequest?>(new Microsoft.Xrm.Sdk.Messages.CreateRequest
            {
                Target = new Entity("account")
                {
                    ["name"] = name ?? "default"
                }
            });
        }
    }

    private sealed class ContextAwareCsvImportCommand : DataverseCsvImportCommandBase
    {
        public override string Name => "Import-ContextAware";
        public override string Description => "Context-aware test import command";
        public override string Usage => "Usage: Import-ContextAware -Path <csvPath>";

        protected override Task ValidateDocumentAsync(CsvDocument csvDocument, CancellationToken cancellationToken)
        {
            return WriteValidationMessageAsync();
        }

        private Task WriteValidationMessageAsync()
        {
            return CommandContext.Output.WriteLineAsync("Context available during validation.");
        }
    }

    private sealed class NullConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            return Task.FromResult<ServiceClient>(null!);
        }
    }
}
