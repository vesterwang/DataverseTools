using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Plugin.Sample.Commands.Import;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Plugin.Tests;

public class ImportAccountsFromCsvCommandTests
{
    [Fact]
    public void Validate_MissingRequiredPath_ReturnsUsageError()
    {
        var command = new ImportAccountsFromCsvCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>(),
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Usage: Import-AccountsFromCsv -Path <csvPath>", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_InvalidUseUpsertType_ReturnsTypeError()
    {
        var command = new ImportAccountsFromCsvCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>
            {
                ["Path"] = "dummy.csv",
                ["UseUpsert"] = "not-bool"
            },
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Argument '-UseUpsert' must be Boolean", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyCsvAndNoHeader_ReturnsZero()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new ImportAccountsFromCsvCommand();
        var csvPath = Path.Combine(Path.GetTempPath(), $"dvt-plugin-csv-{Guid.NewGuid():N}.csv");
        await File.WriteAllTextAsync(csvPath, string.Empty);

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = csvPath,
                    ["HasHeader"] = "false",
                    ["UseUpsert"] = "false"
                },
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("No account rows found in CSV.", output.ToString(), StringComparison.Ordinal);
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

        var configPath = Path.Combine(Path.GetTempPath(), $"dvt-plugin-test-{Guid.NewGuid():N}.json");

        return new CommandContext(
            session,
            configuration,
            new JsonConfigurationStore(configPath),
            new ThrowingConnectionFactory(),
            new EarlyBoundInspector(),
            output);
    }

    private sealed class ThrowingConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Dataverse connection should not be created for this test.");
        }
    }
}
