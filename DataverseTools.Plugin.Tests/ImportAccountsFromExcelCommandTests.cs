using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Plugin.Sample.Commands.Import;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Plugin.Tests;

public class ImportAccountsFromExcelCommandTests
{
    [Fact]
    public void Validate_MissingRequiredPath_ReturnsUsageError()
    {
        var command = new ImportAccountsFromExcelCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>(),
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Usage: Import-AccountsFromExcel -Path <xlsx Path>", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_InvalidHasHeaderType_ReturnsTypeError()
    {
        var command = new ImportAccountsFromExcelCommand();

        var isValid = CommandArgumentValidator.TryValidate(
            command,
            new Dictionary<string, string>
            {
                ["Path"] = "dummy.xlsx",
                ["SheetName"] = "Accounts",
                ["HasHeader"] = "not-bool"
            },
            out var error);

        Assert.False(isValid);
        Assert.NotNull(error);
        Assert.Contains("Argument '-HasHeader' must be Boolean", error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_EmptyWorkbookAndNoHeader_ReturnsZero()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new ImportAccountsFromExcelCommand();
        var workbookPath = CreateEmptyWorkbook();

        try
        {
            var exitCode = await command.ExecuteAsync(
                context,
                new Dictionary<string, string>
                {
                    ["Path"] = workbookPath,
                    ["HasHeader"] = "false"
                },
                CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("No account rows found in worksheet.", output.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            if (File.Exists(workbookPath))
            {
                File.Delete(workbookPath);
            }
        }
    }

    [Fact]
    public async Task ExecuteAsync_MissingWorkbook_ReturnsOne()
    {
        var output = new StringWriter();
        var context = CreateContext(output);
        var command = new ImportAccountsFromExcelCommand();
        var workbookPath = Path.Combine(Path.GetTempPath(), $"dvt-plugin-missing-{Guid.NewGuid():N}.xlsx");

        var exitCode = await command.ExecuteAsync(
            context,
            new Dictionary<string, string>
            {
                ["Path"] = workbookPath
            },
            CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Excel file not found", output.ToString(), StringComparison.Ordinal);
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

    private static string CreateEmptyWorkbook()
    {
        var workbookPath = Path.Combine(Path.GetTempPath(), $"dvt-plugin-excel-{Guid.NewGuid():N}.xlsx");

        using var spreadsheet = SpreadsheetDocument.Create(workbookPath, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook);
        var workbookPart = spreadsheet.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();

        var worksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        worksheetPart.Worksheet = new Worksheet(new SheetData());

        var sheets = workbookPart.Workbook.AppendChild(new Sheets());
        var relationshipId = workbookPart.GetIdOfPart(worksheetPart);
        sheets.Append(new Sheet
        {
            Id = relationshipId,
            SheetId = 1,
            Name = "Accounts"
        });

        workbookPart.Workbook.Save();
        return workbookPath;
    }

    private sealed class ThrowingConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Dataverse connection should not be created for this test.");
        }
    }
}
