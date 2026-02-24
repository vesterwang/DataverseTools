using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Plugin.Sample.Commands.Export;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Plugin.Tests;

public class ExportAccountsToCsvCommandTests
{
    [Fact]
    public void Validate_MissingRequiredPath_ReturnsUsageError()
    {
        var command = new ExportAccountsToCsvCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>(),
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Usage: Export-AccountsToCsv -Path <csvPath>", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_InvalidIncludeDescriptionType_ReturnsTypeError()
    {
        var command = new ExportAccountsToCsvCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>
            {
                ["Path"] = "out.csv",
                ["IncludeDescription"] = "not-bool"
            },
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Argument '-IncludeDescription' must be Boolean", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_ValidIncludeDescription_ReturnsTrue()
    {
        var command = new ExportAccountsToCsvCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>
            {
                ["Path"] = "out.csv",
                ["IncludeDescription"] = "true"
            },
            out var error);

        Assert.True(isValid);
        Assert.Null(error);
    }

    [Fact]
    public async Task ExecuteAsync_NoActiveEnvironment_ReturnsQueryFailure()
    {
        var output = new StringWriter();
        var context = CreateContext(output, activeEnvironmentName: null);
        var command = new ExportAccountsToCsvCommand();
        var outputPath = Path.Combine(Path.GetTempPath(), $"dvt-plugin-export-{Guid.NewGuid():N}.csv");

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = outputPath,
                    ["IncludeDescription"] = "true"
                },
                CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains("Query execution failed", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }
        }
    }

    private static CommandContext CreateContext(TextWriter output, string? activeEnvironmentName)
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
        if (!string.IsNullOrWhiteSpace(activeEnvironmentName))
        {
            session.UseEnvironment(activeEnvironmentName);
        }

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
