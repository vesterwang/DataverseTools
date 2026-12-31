using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Core;
using DataverseTools.Core.Commands.Solution;
using DataverseTools.Core.Commands.WebResource;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using System.IO.Compression;

namespace DataverseTools.Tests;

[Collection("CurrentDirectory")]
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
    public async Task ExportSolutionWorkspace_UnmanagedSolution_ExportsBothZipsAndUnpacksUnmanagedWorkspace()
    {
        var output = new StringWriter();
        var exportRequests = new List<bool>();
        var launcher = new FakeFileLauncher();
        var unmanagedPackage = CreateZipPackage(
            ("customizations.xml", CreateCustomizationsXml()),
            ("WebResources/con_accountjs8000DE1E-A96B-EE11-8DF0-0022480A40EB", "console.log('x');"),
            ("Workflows/ConverttoAccount-3D5F57AF-3087-EE11-8179-0022480AE573.xaml", "<Workflow />"));
        var managedPackage = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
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
                exportRequests.Add(managed);
                return Task.FromResult(managed ? managedPackage : unmanagedPackage);
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core", CancellationToken.None);

            var environmentFolder = Path.Combine(workingDirectory, "solutions", "dev");
            var unmanagedZipPath = Path.Combine(environmentFolder, "contoso_core_1_0_0_21_unmanaged.zip");
            var managedZipPath = Path.Combine(environmentFolder, "contoso_core_1_0_0_21_managed.zip");
            var unpackedPath = Path.Combine(environmentFolder, "contoso_core", "customizations.xml");
            var webResourcePath = Path.Combine(environmentFolder, "contoso_core", "WebResources", "con_accountjs.js");
            var webResourceManifestPath = Path.Combine(environmentFolder, "contoso_core", "webresources.manifest.json");
            var jsConfigPath = Path.Combine(workingDirectory, "solutions", "jsconfig.json");
            var workflowPath = Path.Combine(environmentFolder, "contoso_core", "Workflows", "ConverttoAccount.xaml");
            var entityComponent = Path.Combine(environmentFolder, "contoso_core", "components", "Entities", "Account.json");
            var roleComponent = Path.Combine(environmentFolder, "contoso_core", "components", "Roles", "Sales Manager.json");
            var siteMapComponent = Path.Combine(environmentFolder, "contoso_core", "components", "AppModuleSiteMaps", "contoso CRM.json");
            var componentIndexPath = Path.Combine(environmentFolder, "contoso_core", "index.html");

            Assert.Equal(0, exitCode);
            Assert.Collection(exportRequests, managed => Assert.False(managed), managed => Assert.True(managed));
            Assert.Equal(unmanagedPackage, await File.ReadAllBytesAsync(unmanagedZipPath));
            Assert.Equal(managedPackage, await File.ReadAllBytesAsync(managedZipPath));
            Assert.True(File.Exists(unpackedPath));
            Assert.True(File.Exists(webResourcePath));
            Assert.True(File.Exists(webResourceManifestPath));
            Assert.True(File.Exists(jsConfigPath));
            Assert.True(File.Exists(workflowPath));
            var jsConfig = await File.ReadAllTextAsync(jsConfigPath);
            Assert.Contains("\"types\":", jsConfig);
            Assert.Contains("\"xrm\"", jsConfig);
            Assert.Contains("\"**/*.js\"", jsConfig);
            var webResourceManifest = WebResourceManifestStore.Load(webResourceManifestPath);
            var webResourceEntry = Assert.Single(webResourceManifest.Resources);
            Assert.Equal("con_account.js", webResourceEntry.Name);
            Assert.Equal("WebResources/con_accountjs.js", webResourceEntry.File);
            Assert.Equal("con_account.js", webResourceEntry.DisplayName);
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
            Assert.Contains($"Solution backup created: {unmanagedZipPath}", output.ToString());
            Assert.Contains($"Solution backup created: {managedZipPath}", output.ToString());
            Assert.Contains("Solution unpacked:", output.ToString());
            Assert.Contains("JS config available:", output.ToString());
            Assert.Contains("Web resource manifest generated:", output.ToString());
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

    [Theory]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(true, true, true)]
    public async Task ExportSolutionWorkspace_OutputFolders_CanBeOverriddenIndependently(bool customZip, bool customUnpack, bool singleQuoted)
    {
        var output = new StringWriter();
        var launcher = new FakeFileLauncher();
        var unmanagedPackage = CreateZipPackage(("customizations.xml", CreateCustomizationsXml()));
        var managedPackage = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, managed, _) => Task.FromResult(managed ? managedPackage : unmanagedPackage)
        };
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-export-folders-{Guid.NewGuid():N}");
        var solutionsFolder = Path.Combine(workingDirectory, "solutions");
        var environmentFolder = Path.Combine(solutionsFolder, "dev");
        var zipFolder = customZip ? Path.Combine(workingDirectory, "ZIP backups") : environmentFolder;
        var defaultUnpackFolder = Path.Combine(environmentFolder, "contoso_core");
        var unpackFolder = customUnpack ? Path.Combine(workingDirectory, "unpacked workspace") : defaultUnpackFolder;
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = (customZip, customUnpack, singleQuoted) switch
            {
                (true, true, true) => await runtime.ExecuteAsync(
                    $"Export-SolutionWorkspace -Solution contoso_core -UnpackOutputFolder '{unpackFolder.Replace("'", "''")}' -ZipOutputFolder '{zipFolder.Replace("'", "''")}'",
                    CancellationToken.None),
                (true, true, false) => await runtime.ExecuteArgumentsAsync(
                    ["Export-SolutionWorkspace", "-Solution", "contoso_core", "-ZipOutputFolder", "ZIP backups", "-UnpackOutputFolder", unpackFolder],
                    CancellationToken.None),
                (true, false, _) => await runtime.ExecuteAsync(
                    "Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder \"ZIP backups\"", CancellationToken.None),
                _ => await runtime.ExecuteAsync(
                    $"Export-SolutionWorkspace -Solution contoso_core -UnpackOutputFolder \"{unpackFolder}\"", CancellationToken.None)
            };

            Assert.Equal(0, exitCode);
            const string unmanagedFile = "contoso_core_1_0_0_0_unmanaged.zip";
            const string managedFile = "contoso_core_1_0_0_0_managed.zip";
            Assert.Equal(unmanagedPackage, await File.ReadAllBytesAsync(Path.Combine(zipFolder, unmanagedFile)));
            Assert.Equal(managedPackage, await File.ReadAllBytesAsync(Path.Combine(zipFolder, managedFile)));
            Assert.True(File.Exists(Path.Combine(unpackFolder, "components", "Entities", "Account.json")));
            Assert.True(File.Exists(Path.Combine(unpackFolder, "webresources.manifest.json")));
            Assert.True(File.Exists(Path.Combine(customUnpack ? unpackFolder : solutionsFolder, "jsconfig.json")));
            Assert.Equal(Path.Combine(unpackFolder, "index.html"), launcher.LastOpenedPath);
            if (customZip)
            {
                Assert.False(File.Exists(Path.Combine(environmentFolder, unmanagedFile)));
                Assert.False(File.Exists(Path.Combine(environmentFolder, managedFile)));
            }

            if (customUnpack)
            {
                Assert.False(Directory.Exists(defaultUnpackFolder));
            }
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportSolutionWorkspace_WhenSolutionsJsConfigExists_DoesNotOverwrite()
    {
        var output = new StringWriter();
        var launcher = new FakeFileLauncher();
        var packageBytes = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(packageBytes)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-jsconfig-{Guid.NewGuid():N}");
        var solutionsFolder = Path.Combine(workingDirectory, "solutions");
        var jsConfigPath = Path.Combine(solutionsFolder, "jsconfig.json");
        const string existingJsConfig = "{ \"existing\": true }";
        Directory.CreateDirectory(solutionsFolder);
        await File.WriteAllTextAsync(jsConfigPath, existingJsConfig);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Equal(existingJsConfig, await File.ReadAllTextAsync(jsConfigPath));
            Assert.Contains("JS config available:", output.ToString());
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
    public async Task ExportSolutionWorkspace_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Export-SolutionWorkspace -Solution <name>", output.ToString());
    }

    [Theory]
    [InlineData("-ZipOutputFolder", "ZipOutputFolder")]
    [InlineData("-UnpackOutputFolder", "UnpackOutputFolder")]
    [InlineData("-ZipOutputFolder \"\"", "ZipOutputFolder")]
    [InlineData("-UnpackOutputFolder \"  \"", "UnpackOutputFolder")]
    public async Task ExportSolutionWorkspace_OutputFolderWithoutValue_ReturnsUsageError(string options, string argumentName)
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync($"Export-SolutionWorkspace -Solution contoso_core {options}", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains($"Argument '-{argumentName}' requires a value.", output.ToString());
        Assert.Contains("Usage: Export-SolutionWorkspace", output.ToString());
    }

    [Fact]
    public async Task ExportSolutionWorkspace_WhenCustomUnpackFolderIsNotEmpty_LeavesExistingFilesAndDoesNotExport()
    {
        var output = new StringWriter();
        var exportCalled = false;
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", true, true)),
            ExportHandler = (_, _, _, _) =>
            {
                exportCalled = true;
                return Task.FromResult(CreateZipPackage(("customizations.xml", "<ImportExportXml />")));
            }
        };
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-export-nonempty-{Guid.NewGuid():N}");
        var unpackFolder = Path.Combine(workingDirectory, "workspace");
        var zipFolder = Path.Combine(workingDirectory, "backups");
        Directory.CreateDirectory(unpackFolder);
        var existingFile = Path.Combine(unpackFolder, "keep.txt");

        try
        {
            await File.WriteAllTextAsync(existingFile, "Keep this file");

            var exitCode = await runtime.ExecuteAsync(
                $"Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder \"{zipFolder}\" -UnpackOutputFolder \"{unpackFolder}\"",
                CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains($"Unpack output folder must be new or empty: {unpackFolder}", output.ToString());
            Assert.Contains("Use -OverwriteUnpackedFiles", output.ToString());
            Assert.Equal("Keep this file", await File.ReadAllTextAsync(existingFile));
            Assert.False(Directory.Exists(zipFolder));
            Assert.False(exportCalled);
        }
        finally
        {
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportSolutionWorkspace_OverwriteWithoutUnpackFolder_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(new FakeSolutionCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core -OverwriteUnpackedFiles", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("-OverwriteUnpackedFiles requires -UnpackOutputFolder.", output.ToString());
        Assert.Contains("Usage: Export-SolutionWorkspace", output.ToString());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ExportSolutionWorkspace_OverwritePublishesOnlyPreparedExportFiles(bool validExport)
    {
        var output = new StringWriter();
        var launcher = new FakeFileLauncher();
        var package = CreateZipPackage(
            ("customizations.xml", validExport ? CreateCustomizationsXml() : "<invalid>"),
            ("WebResources/con_accountjs8000DE1E-A96B-EE11-8DF0-0022480A40EB", "console.log('new');"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", true, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(package)
        };
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-export-overwrite-{Guid.NewGuid():N}");
        var zipFolder = Path.Combine(workingDirectory, "backups");
        var unpackFolder = Path.Combine(workingDirectory, "workspace");
        var resourceFolder = Path.Combine(unpackFolder, "WebResources");
        Directory.CreateDirectory(resourceFolder);

        try
        {
            var existingResource = Path.Combine(resourceFolder, "con_accountjs.js");
            var unrelatedFile = Path.Combine(resourceFolder, "keep-8000DE1E-A96B-EE11-8DF0-0022480A40EB.js");
            var jsConfigPath = Path.Combine(unpackFolder, "jsconfig.json");
            await File.WriteAllTextAsync(existingResource, "console.log('old');");
            await File.WriteAllTextAsync(unrelatedFile, "Keep this file");
            await File.WriteAllTextAsync(jsConfigPath, "{ \"existing\": true }");

            var exitCode = await runtime.ExecuteAsync(
                $"Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder '{zipFolder.Replace("'", "''")}' "
                + $"-UnpackOutputFolder '{unpackFolder.Replace("'", "''")}' -OverwriteUnpackedFiles",
                CancellationToken.None);

            Assert.Equal(validExport ? 0 : 1, exitCode);
            Assert.Equal(validExport ? "console.log('new');" : "console.log('old');", await File.ReadAllTextAsync(existingResource));
            Assert.Equal("Keep this file", await File.ReadAllTextAsync(unrelatedFile));
            Assert.Equal("{ \"existing\": true }", await File.ReadAllTextAsync(jsConfigPath));
            Assert.Empty(Directory.GetDirectories(unpackFolder, ".dvt-export-*"));

            var indexPath = Path.Combine(unpackFolder, "index.html");
            if (validExport)
            {
                Assert.Equal(indexPath, launcher.LastOpenedPath);
                Assert.Contains("components/Entities/Account.json", await File.ReadAllTextAsync(indexPath));
                Assert.True(File.Exists(Path.Combine(unpackFolder, "webresources.manifest.json")));
            }
            else
            {
                Assert.Contains("Command failed:", output.ToString());
                Assert.False(File.Exists(Path.Combine(unpackFolder, "customizations.xml")));
                Assert.Null(launcher.LastOpenedPath);
            }
        }
        finally
        {
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportSolutionWorkspace_WhenZipFolderIsInsideDefaultUnpackFolder_RejectsIt()
    {
        var output = new StringWriter();
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(new FakeSolutionCommandOperations()));
        var zipFolder = Path.Combine("solutions", "dev", "contoso_core", "backups");

        var exitCode = await runtime.ExecuteAsync(
            $"Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder \"{zipFolder}\"", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("The ZIP output folder cannot be the unpack folder or a subfolder of it.", output.ToString());
        Assert.Contains("Usage: Export-SolutionWorkspace", output.ToString());
    }

    [Fact]
    public async Task ExportSolutionWorkspace_ManagedSolution_ExportsOnlyManagedZip()
    {
        var output = new StringWriter();
        var exportRequests = new List<bool>();
        var launcher = new FakeFileLauncher();
        var packageBytes = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core Managed", "2.5.0.0", true, true)),
            ExportHandler = (_, _, managed, _) =>
            {
                exportRequests.Add(managed);
                return Task.FromResult(packageBytes);
            }
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-managed-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core_managed", CancellationToken.None);
            var environmentFolder = Path.Combine(workingDirectory, "solutions", "dev");
            var zipPath = Path.Combine(environmentFolder, "contoso_core_managed_2_5_0_0_managed.zip");

            Assert.Equal(0, exitCode);
            Assert.True(Assert.Single(exportRequests));
            Assert.True(File.Exists(zipPath));
            Assert.False(File.Exists(Path.Combine(environmentFolder, "contoso_core_managed_2_5_0_0_unmanaged.zip")));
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
    public async Task ExportSolutionWorkspace_PowerAppsLink_UsesEnvironmentSegmentFromNonGuidEnvironmentIdInUrl()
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

        var runtime = CreateRuntimeWithEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher), "dev", "https://make.powerapps.com/environments/Default-12345678-1234-1234-1234-1234567890ab");
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-env-segment-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core", CancellationToken.None);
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
    public async Task ExportSolutionWorkspace_WhenIndexOpenFails_PrintsWarningAndReturnsZero()
    {
        var output = new StringWriter();
        var packageBytes = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, _, _) => Task.FromResult(packageBytes)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, new ThrowingFileLauncher()));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-open-fail-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core", CancellationToken.None);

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
    public async Task ExportSolutionWorkspace_Failure_WhenSolutionNotFound_ReturnsOne()
    {
        var output = new StringWriter();
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, _, _) => Task.FromResult<SolutionSummary?>(null)
        };

        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations));
        var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution missing_solution", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Solution 'missing_solution' not found.", output.ToString());
    }

    [Fact]
    public async Task ExportSolutionWorkspace_WhenManagedExportFails_ReportsFailureAndKeepsUnmanagedZip()
    {
        var output = new StringWriter();
        var launcher = new FakeFileLauncher();
        var unmanagedPackage = CreateZipPackage(("customizations.xml", "<ImportExportXml />"));
        var operations = new FakeSolutionCommandOperations
        {
            GetHandler = (_, uniqueName, _) => Task.FromResult<SolutionSummary?>(
                new SolutionSummary(Guid.NewGuid(), uniqueName, "Contoso Core", "1.0.0.0", false, true)),
            ExportHandler = (_, _, managed, _) => managed
                ? Task.FromException<byte[]>(new InvalidOperationException("Managed export rejected."))
                : Task.FromResult(unmanagedPackage)
        };
        var runtime = CreateRuntimeWithActiveEnvironment(output, new ExportSolutionWorkspaceCommand(operations, launcher));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-backup-managed-failure-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Export-SolutionWorkspace -Solution contoso_core", CancellationToken.None);
            var environmentFolder = Path.Combine(workingDirectory, "solutions", "dev");
            var unmanagedZipPath = Path.Combine(environmentFolder, "contoso_core_1_0_0_0_unmanaged.zip");

            Assert.Equal(1, exitCode);
            Assert.Contains($"Solution backup created: {unmanagedZipPath}", output.ToString());
            Assert.Contains("Command failed: Managed export rejected.", output.ToString());
            Assert.Equal(unmanagedPackage, await File.ReadAllBytesAsync(unmanagedZipPath));
            Assert.False(File.Exists(Path.Combine(environmentFolder, "contoso_core_1_0_0_0_managed.zip")));
            Assert.Null(launcher.LastOpenedPath);
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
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

    private sealed class FakeFileLauncher : ExportSolutionWorkspaceCommand.IFileLauncher
    {
        public string? LastOpenedPath { get; private set; }

        public void Open(string path)
        {
            LastOpenedPath = path;
        }
    }

    private sealed class ThrowingFileLauncher : ExportSolutionWorkspaceCommand.IFileLauncher
    {
        public void Open(string path)
        {
            throw new InvalidOperationException("browser launch failed");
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



