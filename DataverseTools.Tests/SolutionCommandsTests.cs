using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Solution;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using System.IO.Compression;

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
    public async Task ListSolution_Success_WithNameFilter_PrintsMatchingSolutionsOnly()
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

        var exitCode = await runtime.ExecuteAsync("List-Solution -Name core", CancellationToken.None);

        Assert.Equal(0, exitCode);
        var text = output.ToString();
        Assert.Contains("contoso_core", text);
        Assert.DoesNotContain("contoso_sales", text);
    }

    [Fact]
    public async Task ListSolution_InvalidFilter_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ListSolutionCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("List-Solution -Name", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: List-Solution [-Name <solutionName>]", output.ToString());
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
    public async Task BackupSolution_Success_ExportsAndUnpacksToEnvironmentFolder()
    {
        var output = new StringWriter();
        bool? exportedAsManaged = null;
        var launcher = new FakeFileLauncher();
        var packageBytes = CreateZipPackage(
            ("customizations.xml", CreateCustomizationsXml()),
            ("WebResources/con_accountjs8000DE1E-A96B-EE11-8DF0-0022480A40EB", "console.log('x');"),
            ("Workflows/ConverttoAccount-3D5F57AF-3087-EE11-8179-0022480AE573.xaml", "<Workflow />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(
                    Guid.NewGuid(),
                    uniqueName,
                    "Contoso Core",
                    "1.0.0.21",
                    false,
                    true,
                    new DateTimeOffset(2024, 12, 31, 23, 59, 58, TimeSpan.Zero))),
            ExportHandler = (_, _, managed, _) =>
            {
                exportedAsManaged = managed;
                return Task.FromResult(packageBytes);
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new BackupSolutionCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Backup-Solution -Solution contoso_core", CancellationToken.None);

            var environmentFolder = Path.Combine(workingDirectory, "solutions", "dev");
            var zipPath = Path.Combine(environmentFolder, "contoso_core_1_0_0_21_unmanaged.zip");
            var unpackedPath = Path.Combine(environmentFolder, "contoso_core", "customizations.xml");
            var webResourcePath = Path.Combine(environmentFolder, "contoso_core", "WebResources", "con_accountjs.js");
            var workflowPath = Path.Combine(environmentFolder, "contoso_core", "Workflows", "ConverttoAccount.xaml");
            var entityComponent = Path.Combine(environmentFolder, "contoso_core", "components", "Entities", "Account.json");
            var roleComponent = Path.Combine(environmentFolder, "contoso_core", "components", "Roles", "Sales Manager.json");
            var siteMapComponent = Path.Combine(environmentFolder, "contoso_core", "components", "AppModuleSiteMaps", "contoso CRM.json");
            var componentIndexPath = Path.Combine(environmentFolder, "contoso_core", "index.html");

            Assert.Equal(0, exitCode);
            Assert.False(exportedAsManaged);
            Assert.True(File.Exists(zipPath));
            Assert.True(File.Exists(unpackedPath));
            Assert.True(File.Exists(webResourcePath));
            Assert.True(File.Exists(workflowPath));
            Assert.True(File.Exists(entityComponent));
            Assert.True(File.Exists(roleComponent));
            Assert.True(File.Exists(siteMapComponent));
            Assert.True(File.Exists(componentIndexPath));
            var indexHtml = await File.ReadAllTextAsync(componentIndexPath);
            Assert.Contains("Open Local File", indexHtml);
            Assert.Contains("Open Power Apps", indexHtml);
            Assert.Contains("components/Entities/Account.json", indexHtml);
            Assert.Contains("Component Types", indexHtml);
            Assert.Contains("href=\"#entities\"", indexHtml);
            Assert.Contains("<dt>Version</dt><dd>1.0.0.21</dd>", indexHtml);
            Assert.Contains("<dt>Last Updated</dt><dd>2024-12-31 23:59:58 UTC</dd>", indexHtml);
            Assert.Contains("<dt>Exported At</dt>", indexHtml);
            Assert.Contains("<dt>Environment</dt><dd>dev</dd>", indexHtml);
            Assert.Contains("<dt>Environment URL</dt><dd class=\"url\"><a href=\"https://make.powerapps.com/environments/cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00\" target=\"_blank\" rel=\"noopener\">https://make.powerapps.com/environments/cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00</a></dd>", indexHtml);
            Assert.Contains("https://make.powerapps.com/environments/cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00/solutions/", indexHtml);
            Assert.Equal(componentIndexPath, launcher.LastOpenedPath);
            Assert.Contains("Solution backup created:", output.ToString());
            Assert.Contains("Solution unpacked:", output.ToString());
            Assert.Contains("Customization components generated:", output.ToString());
            Assert.Contains("Component index generated:", output.ToString());
            Assert.Contains("Component index opened in default browser.", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task BackupSolution_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new BackupSolutionCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Backup-Solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Backup-Solution -Solution <name>", output.ToString());
    }

    [Fact]
    public async Task BackupSolution_ManagedSolution_UsesManagedZipSuffix()
    {
        var output = new StringWriter();
        bool? exportedAsManaged = null;
        var launcher = new FakeFileLauncher();
        var packageBytes = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core Managed", "2.5.0.0", true, true)),
            ExportHandler = (_, _, managed, _) =>
            {
                exportedAsManaged = managed;
                return Task.FromResult(packageBytes);
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new BackupSolutionCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-managed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Backup-Solution -Solution contoso_core_managed", CancellationToken.None);
            var zipPath = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core_managed_2_5_0_0_managed.zip");

            Assert.Equal(0, exitCode);
            Assert.True(exportedAsManaged);
            Assert.True(File.Exists(zipPath));
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task BackupSolution_PowerAppsLink_UsesEnvironmentSegmentFromNonGuidEnvironmentIdInUrl()
    {
        var output = new StringWriter();
        var launcher = new FakeFileLauncher();
        var packageBytes = CreateZipPackage(("customizations.xml", CreateCustomizationsXml()));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(packageBytes)
        };

        var runtime = CreateRuntimeWithEnvironment(output, new BackupSolutionCommand(operations, launcher), "dev", "https://make.powerapps.com/environments/Default-12345678-1234-1234-1234-1234567890ab");
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-env-segment-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Backup-Solution -Solution contoso_core", CancellationToken.None);
            var componentIndexPath = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core", "index.html");
            var indexHtml = await File.ReadAllTextAsync(componentIndexPath);

            Assert.Equal(0, exitCode);
            Assert.Contains("https://make.powerapps.com/environments/Default-12345678-1234-1234-1234-1234567890ab/solutions/", indexHtml);
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task BackupSolution_WhenIndexOpenFails_PrintsWarningAndReturnsZero()
    {
        var output = new StringWriter();
        var packageBytes = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(packageBytes)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new BackupSolutionCommand(operations, new ThrowingFileLauncher()));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-open-fail-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Backup-Solution -Solution contoso_core", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("Unable to open component index automatically:", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task BackupSolution_Failure_WhenSolutionNotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, _, _) => Task.FromResult<SolutionSummary?>(null)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new BackupSolutionCommand(operations));
        var exitCode = await runtime.ExecuteAsync("Backup-Solution -Solution missing_solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Solution 'missing_solution' not found.", output.ToString());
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

    [Fact]
    public async Task GenerateErDiagram_Success_WritesInteractiveHtml()
    {
        var output = new StringWriter();
        var launcher = new FakeErDiagramFileLauncher();
        var operations = new FakeSolutionErDiagramOperations
        {
            ModelHandler = (_, _, _) => Task.FromResult<SolutionErDiagramModel?>(
                new SolutionErDiagramModel(
                [
                    new SolutionErEntity(
                        "account",
                        "Account",
                        "Account",
                        [
                            new SolutionErField("name", "Account Name", "StringType"),
                            new SolutionErField("accountnumber", "Account Number", "String")
                        ]),
                    new SolutionErEntity(
                        "contact",
                        "Contact",
                        "Contact",
                        [
                            new SolutionErField("firstname", "First Name", "String"),
                            new SolutionErField("parentcustomerid", "Parent Customer", "Lookup")
                        ])
                ],
                [
                    new SolutionErRelationship("contact_customer_accounts", "N:1", "contact", "account", "N", "1", "parentcustomerid")
                ]))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(operations, launcher));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-erdiagram-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var expectedPath = Path.Combine(workingDirectory, "er-diagram.html");

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Generate-ErDiagram -Solution contoso_core -Path \"{expectedPath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(expectedPath));
            var scriptPath = Path.Combine(workingDirectory, "ErDiagramTemplate.js");
            Assert.True(File.Exists(scriptPath));
            var html = await File.ReadAllTextAsync(expectedPath);
            var script = await File.ReadAllTextAsync(scriptPath);
            Assert.Contains("Entity Relationship Diagram", html);
            Assert.Contains("contact_customer_accounts", html);
            Assert.Contains("\"logicalName\":\"account\"", html);
            Assert.Contains("\"logicalName\":\"contact\"", html);
            Assert.Contains("\"fields\":[{\"logicalName\":\"name\"", html);
            Assert.Contains("\"typeName\":\"String\"", html);
            Assert.DoesNotContain("\"typeName\":\"StringType\"", html);
            Assert.Contains("\"fromCardinality\":\"N\"", html);
            Assert.Contains("\"toCardinality\":\"1\"", html);
            Assert.Contains("\"showRelationshipLabels\":false", html);
            Assert.Contains("Display Name:", script);
            Assert.Contains("Logical Name:", script);
            Assert.Contains("Type:", script);
            Assert.Contains("id=\"saveDiagram\"", html);
            Assert.Contains("id=\"resetLayout\"", html);
            Assert.Contains("id=\"entityList\"", html);
            Assert.Contains("id=\"selectAllEntities\"", html);
            Assert.Contains("id=\"clearAllEntities\"", html);
            Assert.Equal(expectedPath, launcher.LastOpenedPath);
            Assert.Contains("ER diagram generated:", output.ToString());
            Assert.Contains("Entities: 2", output.ToString());
            Assert.Contains("Relationships: 1", output.ToString());
        }
        finally
        {
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateErDiagram_WithShowRelationshipLabelsTrue_WritesFlagInHtml()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionErDiagramOperations
        {
            ModelHandler = (_, _, _) => Task.FromResult<SolutionErDiagramModel?>(
                new SolutionErDiagramModel(
                [
                    new SolutionErEntity("account", "Account", "Account", [new SolutionErField("name", "Account Name", "String")]),
                    new SolutionErEntity("contact", "Contact", "Contact", [new SolutionErField("parentcustomerid", "Parent Customer", "Lookup")])
                ],
                [
                    new SolutionErRelationship("contact_customer_accounts", "N:1", "contact", "account", "N", "1", "parentcustomerid")
                ]))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(operations, new FakeErDiagramFileLauncher()));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-erdiagram-labels-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var expectedPath = Path.Combine(workingDirectory, "er-diagram.html");

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Generate-ErDiagram -Solution contoso_core -Path \"{expectedPath}\" -ShowRelationshipLabels true", CancellationToken.None);

            Assert.Equal(0, exitCode);
            var html = await File.ReadAllTextAsync(expectedPath);
            Assert.Contains("\"showRelationshipLabels\":true", html);
        }
        finally
        {
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateErDiagram_ExcludesSelfRelationships()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionErDiagramOperations
        {
            ModelHandler = (_, _, _) => Task.FromResult<SolutionErDiagramModel?>(
                new SolutionErDiagramModel(
                [
                    new SolutionErEntity("account", "Account", "Account", [new SolutionErField("name", "Account Name", "String")]),
                    new SolutionErEntity("contact", "Contact", "Contact", [new SolutionErField("parentcustomerid", "Parent Customer", "Lookup")])
                ],
                [
                    new SolutionErRelationship("account_self", "N:1", "account", "account", "N", "1", "primarycontactid"),
                    new SolutionErRelationship("contact_customer_accounts", "N:1", "contact", "account", "N", "1", "parentcustomerid")
                ]))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(operations, new FakeErDiagramFileLauncher()));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-erdiagram-selfrel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var expectedPath = Path.Combine(workingDirectory, "er-diagram.html");

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Generate-ErDiagram -Solution contoso_core -Path \"{expectedPath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            var html = await File.ReadAllTextAsync(expectedPath);
            Assert.DoesNotContain("account_self", html);
            Assert.Contains("contact_customer_accounts", html);
            Assert.Contains("Relationships: 1", output.ToString());
        }
        finally
        {
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateErDiagram_DeduplicatesRelationshipsBetweenSameEntities()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionErDiagramOperations
        {
            ModelHandler = (_, _, _) => Task.FromResult<SolutionErDiagramModel?>(
                new SolutionErDiagramModel(
                [
                    new SolutionErEntity("account", "Account", "Account", [new SolutionErField("name", "Account Name", "String")]),
                    new SolutionErEntity("contact", "Contact", "Contact", [new SolutionErField("parentcustomerid", "Parent Customer", "Lookup")])
                ],
                [
                    new SolutionErRelationship("contact_customer_accounts", "N:1", "contact", "account", "N", "1", "parentcustomerid"),
                    new SolutionErRelationship("account_primary_contact", "N:1", "account", "contact", "N", "1", "primarycontactid")
                ]))
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(operations, new FakeErDiagramFileLauncher()));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-erdiagram-dedupe-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var expectedPath = Path.Combine(workingDirectory, "er-diagram.html");

        try
        {
            var exitCode = await runtime.ExecuteAsync($"Generate-ErDiagram -Solution contoso_core -Path \"{expectedPath}\"", CancellationToken.None);

            Assert.Equal(0, exitCode);
            var html = await File.ReadAllTextAsync(expectedPath);
            var hasContactCustomerAccounts = html.Contains("contact_customer_accounts", StringComparison.Ordinal);
            var hasAccountPrimaryContact = html.Contains("account_primary_contact", StringComparison.Ordinal);
            Assert.NotEqual(hasContactCustomerAccounts, hasAccountPrimaryContact);
            Assert.Contains("Relationships: 1", output.ToString());
        }
        finally
        {
            if (Directory.Exists(workingDirectory))
            {
                Directory.Delete(workingDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public async Task GenerateErDiagram_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(new FakeSolutionErDiagramOperations()));

        var exitCode = await runtime.ExecuteAsync("Generate-ErDiagram", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Generate-ErDiagram -Solution <name> [-Path <htmlPath>] [-ShowRelationshipLabels <true|false>]", output.ToString());
    }

    [Fact]
    public async Task GenerateErDiagram_Failure_WhenSolutionNotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionErDiagramOperations
        {
            ModelHandler = (_, _, _) => Task.FromResult<SolutionErDiagramModel?>(null)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new GenerateErDiagramCommand(operations));
        var exitCode = await runtime.ExecuteAsync("Generate-ErDiagram -Solution missing_solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Solution 'missing_solution' not found.", output.ToString());
    }

    private static CommandRuntime CreateRuntimeWithActiveEnvironment(TextWriter output, IToolCommand command)
    {
        return CreateRuntimeWithEnvironment(output, command, "dev", "https://make.powerapps.com/environments/cb5f5353-4c57-e82a-a84f-eb5a9d0a4c00");
    }

    private static CommandRuntime CreateRuntimeWithEnvironment(TextWriter output, IToolCommand command, string environmentName, string environmentUrl)
    {
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = environmentName,
                    ConnectionString = $"AuthType=OAuth;Url={environmentUrl};ClientId=app;RedirectUri=http://localhost;"
                }
            ]
        };

        var session = new EnvironmentSession();
        session.UseEnvironment(environmentName);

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
                ConnectionString = $"AuthType=OAuth;Url=https://{environmentName}.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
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

    private sealed class FakeSolutionErDiagramOperations : ISolutionErDiagramOperations
    {
        public Func<ServiceClient, string, CancellationToken, Task<SolutionErDiagramModel?>>? ModelHandler { get; init; }

        public Task<SolutionErDiagramModel?> GetDiagramModelAsync(ServiceClient connection, string solutionUniqueName, CancellationToken cancellationToken)
        {
            if (ModelHandler is null)
            {
                return Task.FromResult<SolutionErDiagramModel?>(new SolutionErDiagramModel([], []));
            }

            return ModelHandler(connection, solutionUniqueName, cancellationToken);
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

    private sealed class FakeFileLauncher : BackupSolutionCommand.IFileLauncher
    {
        public string? LastOpenedPath { get; private set; }

        public void Open(string path)
        {
            LastOpenedPath = path;
        }
    }

    private sealed class ThrowingFileLauncher : BackupSolutionCommand.IFileLauncher
    {
        public void Open(string path)
        {
            throw new InvalidOperationException("browser launch failed");
        }
    }

    private sealed class FakeErDiagramFileLauncher : GenerateErDiagramCommand.IFileLauncher
    {
        public string? LastOpenedPath { get; private set; }

        public void Open(string path)
        {
            LastOpenedPath = path;
        }
    }

    private static byte[] CreateZipPackage(params (string EntryName, string Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (entryName, content) in entries)
            {
                var entry = archive.CreateEntry(entryName);
                using var entryStream = entry.Open();
                using var writer = new StreamWriter(entryStream);
                writer.Write(content);
            }
        }

        return stream.ToArray();
    }

    private static string CreateCustomizationsXml()
    {
        return """
               <ImportExportXml>
                 <Entities>
                   <Entity>
                     <Name>Account</Name>
                   </Entity>
                 </Entities>
                 <Roles>
                   <Role name="Sales Manager">
                     <RolePrivileges />
                   </Role>
                 </Roles>
                 <WebResources>
                   <WebResource>
                     <Name>con_account.js</Name>
                     <WebResourceType>3</WebResourceType>
                     <FileName>/WebResources/con_accountjs8000DE1E-A96B-EE11-8DF0-0022480A40EB</FileName>
                   </WebResource>
                 </WebResources>
                 <AppModuleSiteMaps>
                   <AppModuleSiteMap>
                     <SiteMapUniqueName>con_contosoCRM</SiteMapUniqueName>
                     <LocalizedNames>
                       <LocalizedName description="contoso CRM" languagecode="1033" />
                     </LocalizedNames>
                   </AppModuleSiteMap>
                 </AppModuleSiteMaps>
               </ImportExportXml>
               """;
    }
}

