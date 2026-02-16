using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Csv;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Tests;

public class DataverseCsvExportCommandBaseTests
{
    [Fact]
    public async Task ExecuteAsync_MissingPath_ReturnsUsageError()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new TestCsvExportCommand([]);

        var exitCode = await command.ExecuteAsync(context, new Dictionary<string, string>(), CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Export-Test", output.ToString());
    }

    [Fact]
    public async Task ExecuteAsync_QueryFailure_ReturnsError()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new ThrowingCsvExportCommand();

        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-export-{Guid.NewGuid():N}.csv");

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath
                },
                CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains("Query execution failed: boom", output.ToString());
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
    public async Task ExecuteAsync_WithRows_WritesCsvFile()
    {
        var output = new StringWriter();
        var context = CreateContext(output);

        var account = new Entity("account")
        {
            ["name"] = "Contoso, Ltd",
            ["accountnumber"] = "AC\"1001",
            ["revenue"] = new Money(12345.67m),
            ["ownerid"] = new EntityReference("systemuser", Guid.NewGuid())
            {
                Name = "Adele Vance"
            },
            ["isprivate"] = false
        };

        var command = new TestCsvExportCommand([account]);
        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-export-{Guid.NewGuid():N}.csv");

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath
                },
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(csvPath));

            var fileText = await File.ReadAllTextAsync(csvPath);
            Assert.Contains("name,accountnumber,revenue,ownerid,isprivate", fileText);
            Assert.Contains("\"Contoso, Ltd\"", fileText);
            Assert.Contains("\"AC\"\"1001\"", fileText);
            Assert.Contains("12345.67", fileText);
            Assert.Contains("Adele Vance", fileText);
            Assert.Contains("false", fileText);
            Assert.Contains("Export completed. Rows: 1", output.ToString());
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
                    Name = "dev",
                    Url = "https://org.crm.dynamics.com"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment("dev");

        return new CommandContext(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }

    private sealed class TestCsvExportCommand(IReadOnlyList<Entity> entities) : DataverseCsvExportCommandBase
    {
        public override string Name => "Export-Test";
        public override string Description => "Test export command";
        public override string Usage => "Usage: Export-Test -Path <csvPath>";

        protected override Task<IReadOnlyList<object?>> GetRowsAsync(
            CommandContext context,
            IReadOnlyDictionary<string, string> arguments,
            CancellationToken cancellationToken)
        {
            return Task.FromResult<IReadOnlyList<object?>>(entities.Cast<object?>().ToArray());
        }
    }

    private sealed class ThrowingCsvExportCommand : DataverseCsvExportCommandBase
    {
        public override string Name => "Export-Test";
        public override string Description => "Test export command";
        public override string Usage => "Usage: Export-Test -Path <csvPath>";

        protected override Task<IReadOnlyList<object?>> GetRowsAsync(
            CommandContext context,
            IReadOnlyDictionary<string, string> arguments,
            CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("boom");
        }
    }
}