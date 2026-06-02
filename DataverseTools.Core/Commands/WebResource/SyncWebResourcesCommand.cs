using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.WebResource;

public sealed class SyncWebResourcesCommand : IToolCommand
{
    private readonly IWebResourceCommandOperations operations;
    private readonly IConfirmationReader confirmationReader;

    public interface IConfirmationReader
    {
        Task<bool> ConfirmAsync(string prompt, CancellationToken cancellationToken);
    }

    private sealed class ConsoleConfirmationReader : IConfirmationReader
    {
        public Task<bool> ConfirmAsync(string prompt, CancellationToken cancellationToken)
        {
            Console.Write(prompt);
            try
            {
                var key = Console.ReadKey(intercept: false);
                Console.WriteLine();
                return Task.FromResult(key.KeyChar is 'y' or 'Y');
            }
            catch (InvalidOperationException)
            {
                var answer = Console.ReadLine();
                return Task.FromResult(string.Equals(answer, "y", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(answer, "yes", StringComparison.OrdinalIgnoreCase));
            }
        }
    }

    public SyncWebResourcesCommand()
        : this(new DataverseWebResourceCommandOperations(), new ConsoleConfirmationReader())
    {
    }

    public SyncWebResourcesCommand(IWebResourceCommandOperations operations, IConfirmationReader? confirmationReader = null)
    {
        this.operations = operations;
        this.confirmationReader = confirmationReader ?? new ConsoleConfirmationReader();
    }

    public string Name => "Sync-WebResources";
    public string Description => "Previews, confirms, syncs, and publishes local web resources for a backed-up solution.";
    public string Usage => "Usage: Sync-WebResources -Solution <name>";

    [CommandArgument("Solution", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var solutionName, "Solution");
        var activeEnvironment = context.GetRequiredActiveEnvironment();
        var solutionFolder = Path.Combine(Directory.GetCurrentDirectory(), "solutions", activeEnvironment.Name, solutionName);
        var manifestPath = Path.Combine(solutionFolder, "webresources.manifest.json");

        if (!Directory.Exists(solutionFolder) || !File.Exists(manifestPath))
        {
            await context.Output.WriteLineAsync($"Solution backup folder or web resource manifest was not found for '{solutionName}'.");
            await context.Output.WriteLineAsync($"Run Export-SolutionWorkspace -Solution {solutionName} first.");
            return 1;
        }

        var manifest = WebResourceManifestStore.Load(manifestPath);
        var manifestDirectory = Path.GetDirectoryName(Path.GetFullPath(manifestPath)) ?? Directory.GetCurrentDirectory();
        var duplicateName = manifest.Resources
            .GroupBy(resource => resource.Name, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1)
            ?.Key;
        if (!string.IsNullOrWhiteSpace(duplicateName))
        {
            await context.Output.WriteLineAsync($"Manifest contains duplicate web resource name '{duplicateName}'.");
            return 1;
        }

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var remoteByName = await operations.GetWebResourcesByNameAsync(
            connection,
            manifest.Resources.Select(resource => resource.Name).ToArray(),
            cancellationToken);

        var plan = BuildPlan(manifestDirectory, manifest, remoteByName);
        await WritePreviewAsync(context, plan);

        if (!plan.HasChanges)
        {
            await context.Output.WriteLineAsync("No web resource changes detected.");
            return 0;
        }

        bool confirmed;
        using (context.PauseProgressIndicator())
        {
            confirmed = await confirmationReader.ConfirmAsync("Push and publish these web resource changes? [y/N] ", cancellationToken);
        }

        if (!confirmed)
        {
            await context.Output.WriteLineAsync("Sync cancelled.");
            return 1;
        }

        var changedIds = new List<Guid>();
        foreach (var item in plan.Create)
        {
            var id = await operations.CreateWebResourceAsync(
                connection,
                ToUpsert(item),
                solutionName,
                cancellationToken);
            changedIds.Add(id);
        }

        foreach (var item in plan.Update)
        {
            await operations.UpdateWebResourceAsync(connection, item.Remote!.WebResourceId, ToUpsert(item), cancellationToken);
            changedIds.Add(item.Remote.WebResourceId);
        }

        var deletedCount = 0;
        foreach (var item in plan.Delete)
        {
            await operations.DeleteWebResourceAsync(connection, item.Remote!.WebResourceId, cancellationToken);
            changedIds.Add(item.Remote.WebResourceId);
            manifest.Resources.Remove(item.Entry);
            deletedCount++;
        }

        if (changedIds.Count > 0)
        {
            await operations.PublishWebResourcesAsync(connection, changedIds, cancellationToken);
        }

        if (plan.Create.Count > 0 || plan.Update.Count > 0 || deletedCount > 0)
        {
            WebResourceManifestStore.Save(manifestPath, manifest);
        }

        await context.Output.WriteLineAsync($"Web resource sync complete. Created: {plan.Create.Count}, Updated: {plan.Update.Count}, Deleted: {deletedCount}, Published: {changedIds.Count}.");
        return 0;
    }

    private static WebResourceSyncPlan BuildPlan(
        string manifestDirectory,
        WebResourceManifest manifest,
        IReadOnlyDictionary<string, WebResourceSummary> remoteByName)
    {
        var create = new List<WebResourceSyncItem>();
        var update = new List<WebResourceSyncItem>();
        var delete = new List<WebResourceSyncItem>();
        var unchanged = new List<WebResourceSyncItem>();
        var stale = new List<WebResourceSyncItem>();

        foreach (var entry in manifest.Resources)
        {
            var localPath = Path.GetFullPath(Path.Combine(manifestDirectory, entry.File));
            var localExists = File.Exists(localPath);
            remoteByName.TryGetValue(entry.Name, out var remote);
            var item = new WebResourceSyncItem(entry, localPath, remote);

            if (localExists && remote is null)
            {
                create.Add(item);
                continue;
            }

            if (localExists && remote is not null)
            {
                var localContent = Convert.ToBase64String(File.ReadAllBytes(localPath));
                if (!string.Equals(localContent, remote.Content, StringComparison.Ordinal))
                {
                    update.Add(item);
                    continue;
                }

                unchanged.Add(item);
                continue;
            }

            if (!localExists && remote is not null)
            {
                delete.Add(item);
                continue;
            }

            stale.Add(item);
        }

        return new WebResourceSyncPlan(create, update, delete, unchanged, stale);
    }

    private static async Task WritePreviewAsync(CommandContext context, WebResourceSyncPlan plan)
    {
        await context.Output.WriteLineAsync("Web resource sync preview:");
        await WriteGroupAsync(context, "New", plan.Create);
        await WriteGroupAsync(context, "Updated", plan.Update);
        await WriteGroupAsync(context, "Deleted", plan.Delete);
        if (plan.Stale.Count > 0)
        {
            await WriteGroupAsync(context, "Missing local and remote", plan.Stale);
        }

        await context.Output.WriteLineAsync($"Publish: {plan.Create.Count + plan.Update.Count + plan.Delete.Count} changed resources");
    }

    private static async Task WriteGroupAsync(CommandContext context, string heading, IReadOnlyCollection<WebResourceSyncItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        await context.Output.WriteLineAsync($"{heading}:");
        foreach (var item in items.OrderBy(i => i.Entry.Name, StringComparer.OrdinalIgnoreCase))
        {
            await context.Output.WriteLineAsync($"  {item.Entry.Name}");
        }
    }

    private static WebResourceUpsert ToUpsert(WebResourceSyncItem item)
    {
        var content = Convert.ToBase64String(File.ReadAllBytes(item.LocalPath));
        return new WebResourceUpsert(
            item.Entry.Name,
            string.IsNullOrWhiteSpace(item.Entry.DisplayName) ? item.Entry.Name : item.Entry.DisplayName,
            ResolveTypeCode(item),
            content);
    }

    private static int ResolveTypeCode(WebResourceSyncItem item)
    {
        var extension = Path.GetExtension(item.LocalPath);
        var typeCode = extension.ToLowerInvariant() switch
        {
            ".html" or ".htm" => 1,
            ".css" => 2,
            ".js" => 3,
            ".xml" => 4,
            ".png" => 5,
            ".jpg" or ".jpeg" => 6,
            ".gif" => 7,
            ".xap" => 8,
            ".xsl" or ".xslt" => 9,
            ".ico" => 10,
            ".svg" => 11,
            ".resx" => 12,
            _ => 0
        };

        if (typeCode != 0)
        {
            return typeCode;
        }

        if (item.Remote is not null && item.Remote.TypeCode != 0)
        {
            return item.Remote.TypeCode;
        }

        throw new InvalidOperationException($"Unable to infer web resource type for '{item.Entry.Name}' from file '{item.Entry.File}'.");
    }

    private sealed record WebResourceSyncItem(
        WebResourceManifestEntry Entry,
        string LocalPath,
        WebResourceSummary? Remote);

    private sealed record WebResourceSyncPlan(
        IReadOnlyList<WebResourceSyncItem> Create,
        IReadOnlyList<WebResourceSyncItem> Update,
        IReadOnlyList<WebResourceSyncItem> Delete,
        IReadOnlyList<WebResourceSyncItem> Unchanged,
        IReadOnlyList<WebResourceSyncItem> Stale)
    {
        public bool HasChanges => Create.Count > 0 || Update.Count > 0 || Delete.Count > 0;
    }
}
