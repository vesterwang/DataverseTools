using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.WebResource;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests;

[Collection("CurrentDirectory")]
public class WebResourceCommandsTests
{
    [Fact]
    public async Task SyncWebResources_MissingRequiredArgument_ReturnsUsageError()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output, new SyncWebResourcesCommand(new FakeWebResourceCommandOperations()));

        var exitCode = await runtime.ExecuteAsync("Sync-WebResources", CancellationToken.None);

        Assert.Equal(1, exitCode);
        Assert.Contains("Usage: Sync-WebResources -Solution <name>", output.ToString());
    }

    [Fact]
    public async Task SyncWebResources_WhenBackupFolderMissing_AsksUserToBackupFirst()
    {
        var output = new StringWriter();
        var runtime = CreateRuntime(output, new SyncWebResourcesCommand(new FakeWebResourceCommandOperations()));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-webresources-missing-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Sync-WebResources -Solution contoso_core", CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains("Solution backup folder or web resource manifest was not found for 'contoso_core'.", output.ToString());
            Assert.Contains("Run Export-SolutionWorkspace -Solution contoso_core first.", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SyncWebResources_WhenUserCancels_DoesNotApplyChanges()
    {
        var output = new StringWriter();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-webresources-cancel-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var solutionFolder = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core");
        Directory.CreateDirectory(solutionFolder);
        var scriptPath = Path.Combine(solutionFolder, "account.js");
        await File.WriteAllTextAsync(scriptPath, "console.log('local');");
        CreateManifest(solutionFolder, ("contoso_/account.js", "account.js"));
        var operations = new FakeWebResourceCommandOperations();
        var runtime = CreateRuntime(output, new SyncWebResourcesCommand(operations, new FakeConfirmationReader(false)));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Sync-WebResources -Solution contoso_core", CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Empty(operations.Created);
            Assert.Contains("New:", output.ToString());
            Assert.Contains("Sync cancelled.", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SyncWebResources_WhileWaitingForConfirmation_DoesNotWriteProgressIndicator()
    {
        var output = new StringWriter();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-webresources-confirm-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var solutionFolder = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core");
        Directory.CreateDirectory(solutionFolder);
        await File.WriteAllTextAsync(Path.Combine(solutionFolder, "account.js"), "console.log('local');");
        CreateManifest(solutionFolder, ("contoso_/account.js", "account.js"));
        var runtime = CreateRuntime(
            output,
            new SyncWebResourcesCommand(new FakeWebResourceCommandOperations(), new DelayedConfirmationReader(false, TimeSpan.FromMilliseconds(70))),
            TimeSpan.FromMilliseconds(20));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Sync-WebResources -Solution contoso_core", CancellationToken.None);

            Assert.Equal(1, exitCode);
            Assert.Contains("Sync cancelled.", output.ToString());
            Assert.DoesNotContain("Processing 'Sync-WebResources'... elapsed", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SyncWebResources_AfterConfirmation_ResumesProgressIndicator()
    {
        var output = new StringWriter();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-webresources-resume-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var solutionFolder = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core");
        Directory.CreateDirectory(solutionFolder);
        await File.WriteAllTextAsync(Path.Combine(solutionFolder, "account.js"), "console.log('local');");
        CreateManifest(solutionFolder, ("contoso_/account.js", "account.js"));
        var operations = new FakeWebResourceCommandOperations
        {
            PublishDelay = TimeSpan.FromMilliseconds(70)
        };
        var runtime = CreateRuntime(
            output,
            new SyncWebResourcesCommand(operations, new FakeConfirmationReader(true)),
            TimeSpan.FromMilliseconds(20));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Sync-WebResources -Solution contoso_core", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Contains("Web resource sync complete.", output.ToString());
            Assert.Contains("Processing 'Sync-WebResources'... elapsed", output.ToString());
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    [Fact]
    public async Task SyncWebResources_Apply_CreatesUpdatesDeletesPublishesAndUpdatesManifest()
    {
        var output = new StringWriter();
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"dvt-webresources-sync-{Guid.NewGuid():N}");
        Directory.CreateDirectory(workingDirectory);
        var solutionFolder = Path.Combine(workingDirectory, "solutions", "dev", "contoso_core");
        Directory.CreateDirectory(solutionFolder);
        await File.WriteAllTextAsync(Path.Combine(solutionFolder, "new.js"), "console.log('new');");
        await File.WriteAllTextAsync(Path.Combine(solutionFolder, "changed.js"), "console.log('changed');");
        var manifestPath = CreateManifest(
            solutionFolder,
            ("contoso_/new.js", "new.js"),
            ("contoso_/changed.js", "changed.js"),
            ("contoso_/deleted.js", "deleted.js"));
        var changedId = Guid.NewGuid();
        var deletedId = Guid.NewGuid();
        var operations = new FakeWebResourceCommandOperations
        {
            Remote =
            {
                ["contoso_/changed.js"] = new WebResourceSummary(
                    changedId,
                    "contoso_/changed.js",
                    "Changed",
                    3,
                    Convert.ToBase64String("console.log('remote');"u8.ToArray())),
                ["contoso_/deleted.js"] = new WebResourceSummary(
                    deletedId,
                    "contoso_/deleted.js",
                    "Deleted",
                    3,
                    Convert.ToBase64String("console.log('deleted');"u8.ToArray()))
            }
        };
        var runtime = CreateRuntime(output, new SyncWebResourcesCommand(operations, new FakeConfirmationReader(true)));
        var originalCurrentDirectory = Directory.GetCurrentDirectory();

        try
        {
            Directory.SetCurrentDirectory(workingDirectory);
            var exitCode = await runtime.ExecuteAsync("Sync-WebResources -Solution contoso_core", CancellationToken.None);

            Assert.Equal(0, exitCode);
            Assert.Single(operations.Created);
            Assert.Single(operations.Updated);
            Assert.Equal(3, operations.Created[0].TypeCode);
            Assert.Equal(3, operations.Updated[0].WebResource.TypeCode);
            Assert.Equal([deletedId], operations.Deleted);
            Assert.Equal(3, operations.Published.Count);
            Assert.Contains("Web resource sync complete. Created: 1, Updated: 1, Deleted: 1, Published: 3.", output.ToString());

            var savedManifest = WebResourceManifestStore.Load(manifestPath);
            Assert.DoesNotContain(savedManifest.Resources, resource => resource.Name == "contoso_/deleted.js");
            Assert.Contains(savedManifest.Resources, resource => resource.Name == "contoso_/new.js");
            Assert.Contains(savedManifest.Resources, resource => resource.Name == "contoso_/changed.js");
        }
        finally
        {
            Directory.SetCurrentDirectory(originalCurrentDirectory);
            Directory.Delete(workingDirectory, recursive: true);
        }
    }

    private static CommandRuntime CreateRuntime(TextWriter output, IToolCommand command, TimeSpan? progressIndicatorInterval = null)
    {
        var configuration = new ToolsConfiguration
        {
            Environments =
            [
                new EnvironmentDefinition
                {
                    Name = "dev",
                    ConnectionString = "AuthType=OAuth;Url=https://dev.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
                }
            ]
        };
        var session = new EnvironmentSession();
        session.UseEnvironment("dev");
        var runtime = new CommandRuntime(
            session,
            configuration,
            new InMemoryConfigurationStore(configuration),
            new FakeConnectionFactory(),
            new EarlyBoundInspector(),
            output,
            progressIndicatorInterval);
        runtime.RegisterModule(new SingleCommandModule(command));
        return runtime;
    }

    private static string CreateManifest(string folder, params (string Name, string File)[] resources)
    {
        var manifestPath = Path.Combine(folder, "webresources.manifest.json");
        var manifest = new WebResourceManifest
        {
            Resources = resources
                .Select(resource => new WebResourceManifestEntry
                {
                    Name = resource.Name,
                    File = resource.File,
                    DisplayName = resource.Name
                })
                .ToList()
        };
        WebResourceManifestStore.Save(manifestPath, manifest);
        return manifestPath;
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

    private sealed class FakeConfirmationReader(bool confirm) : SyncWebResourcesCommand.IConfirmationReader
    {
        public Task<bool> ConfirmAsync(string prompt, CancellationToken cancellationToken)
        {
            return Task.FromResult(confirm);
        }
    }

    private sealed class DelayedConfirmationReader(bool confirm, TimeSpan delay) : SyncWebResourcesCommand.IConfirmationReader
    {
        public async Task<bool> ConfirmAsync(string prompt, CancellationToken cancellationToken)
        {
            await Task.Delay(delay, cancellationToken);
            return confirm;
        }
    }

    private sealed class FakeWebResourceCommandOperations : IWebResourceCommandOperations
    {
        public Dictionary<string, WebResourceSummary> Remote { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<WebResourceUpsert> Created { get; } = [];
        public List<(Guid Id, WebResourceUpsert WebResource)> Updated { get; } = [];
        public List<Guid> Deleted { get; } = [];
        public List<Guid> Published { get; } = [];
        public TimeSpan PublishDelay { get; set; }

        public Task<IReadOnlyDictionary<string, WebResourceSummary>> GetWebResourcesByNameAsync(
            ServiceClient connection,
            IReadOnlyCollection<string> names,
            CancellationToken cancellationToken)
        {
            var result = Remote
                .Where(pair => names.Contains(pair.Key, StringComparer.OrdinalIgnoreCase))
                .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
            return Task.FromResult<IReadOnlyDictionary<string, WebResourceSummary>>(result);
        }

        public Task<Guid> CreateWebResourceAsync(
            ServiceClient connection,
            WebResourceUpsert webResource,
            string? solutionUniqueName,
            CancellationToken cancellationToken)
        {
            var id = Guid.NewGuid();
            Created.Add(webResource);
            return Task.FromResult(id);
        }

        public Task UpdateWebResourceAsync(
            ServiceClient connection,
            Guid webResourceId,
            WebResourceUpsert webResource,
            CancellationToken cancellationToken)
        {
            Updated.Add((webResourceId, webResource));
            return Task.CompletedTask;
        }

        public Task DeleteWebResourceAsync(ServiceClient connection, Guid webResourceId, CancellationToken cancellationToken)
        {
            Deleted.Add(webResourceId);
            return Task.CompletedTask;
        }

        public async Task PublishWebResourcesAsync(ServiceClient connection, IReadOnlyCollection<Guid> webResourceIds, CancellationToken cancellationToken)
        {
            if (PublishDelay > TimeSpan.Zero)
            {
                await Task.Delay(PublishDelay, cancellationToken);
            }

            Published.AddRange(webResourceIds);
        }
    }
}

[CollectionDefinition("CurrentDirectory")]
public sealed class CurrentDirectoryCollectionDefinition
{
}
