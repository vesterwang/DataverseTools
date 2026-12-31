# Extending DataverseTools

Create a class library that references `DataverseTools.Core`.

You can expose commands using either pattern:

- Implement `IToolModule` and return command instances explicitly.
- Or add command classes implementing `IToolCommand`; they are auto-discovered when no module type exists in the plugin assembly.

## Minimal module

```csharp
using DataverseTools.Core.Runtime;

public sealed class CustomModule : IToolModule
{
    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new GetHelloCommand();
    }

    private sealed class GetHelloCommand : IToolCommand
    {
        public string Name => "Get-Hello";
        public string Description => "Example command.";
        public string Usage => "Usage: Get-Hello";
        public bool SuppressProgressIndicator => false;
        public bool RequiresActiveEnvironment => true;

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            await context.Output.WriteLineAsync("Hello from plugin");
            return 0;
        }
    }
}
```

Category is derived automatically:

- Built-in commands: namespace segment after `.Commands.` (for example `DataverseTools.Core.Commands.Environment` => `Environment`).
- Plugin commands: `Plugins.{lastNamespaceSegment}` (for example `DataverseTools.Plugin.Sample.Commands` => `Plugins.Commands`, `DataverseTools.Plugin.Sample.Commands.Import` => `Plugins.Import`).

## New plugin project example

Create a new plugin project and add one command:

```powershell
dotnet new classlib -n DataverseTools.Plugin.MyTools -f net10.0
dotnet add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj reference DataverseTools.Core/DataverseTools.Core.csproj
dotnet sln DataverseTools.sln add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj
```

Add `Commands/GetPluginHealthCommand.cs`:

```csharp
using DataverseTools.Core.Runtime;

namespace DataverseTools.Plugin.MyTools.Commands;

public sealed class GetPluginHealthCommand : IToolCommand
{
    public string Name => "Get-PluginHealth";
    public string Description => "Checks plugin wiring and active environment selection.";
    public string Usage => "Usage: Get-PluginHealth";
    public bool SuppressProgressIndicator => false;  // Show progress for long operations (default)
    public bool RequiresActiveEnvironment => true;   // Command needs environment connection (default)

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var environment = context.GetActiveEnvironment();
        if (environment is null)
        {
            await context.Output.WriteLineAsync("No active environment selected.");
            return 1;
        }

        await context.Output.WriteLineAsync($"Plugin healthy. Active environment: {environment.Name}");
        return 0;
    }
}
```

If you need custom command wiring, you can still implement `IToolModule`.

Build and copy the plugin DLL to `plugins` folder, then run `List-Command -Category Plugins.Commands` or `List-Command -Category Plugins.Import`.

## Plugin deployment

1. Build your plugin DLL.
2. Copy it to `plugins` folder next to where CLI runs.
3. Start CLI and run `List-Command`.

## Dataverse access inside command

Use `await context.GetOrCreateConnectionAsync(cancellationToken)`.

## CSV import command base

For CSV-to-Dataverse import commands, inherit `DataverseTools.Core.Csv.DataverseCsvImportCommandBase`.

The base class handles:

- `-Path`, `-Delimiter`, `-HasHeader` argument parsing
- CSV file parsing/loading
- Import loop + create calls
- success/skipped/failure summary output

To add plugin-specific arguments, override `ExecuteAsync(...)`, add extra `[CommandArgument(...)]` attributes, then call `ExecuteImportAsync(context, arguments, cancellationToken)` to reuse the base pipeline.

Your command can implement row mapping in `MapRowToEntityAsync(...)` (and optional validation in `ValidateDocumentAsync(...)`).
For row-first request generation, override `BuildImportRequestAsync(...)` and build `OrganizationRequest` directly from `ListRow`.

Inherited commands now receive `serviceClient` in base hooks, so they can query Dataverse during import (for example, check if an account already exists before create):

- `ValidateDocumentAsync(CsvDocument csvDocument, CommandContext context, CancellationToken cancellationToken)`
- `MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)`
- `BuildImportRequestAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)` (optional row-first hook; return `null` to skip row)
- `ImportEntityAsync(Entity entity, ServiceClient serviceClient, CancellationToken cancellationToken)`

## CSV export command base

For Dataverse-to-CSV export commands, inherit `DataverseTools.Core.Csv.DataverseCsvExportCommandBase`.

The base class handles:

- `-Path`, `-Delimiter`, `-Append` argument parsing
- query failure handling and CSV write pipeline
- success/failure summary output

To add plugin-specific arguments, override `ExecuteAsync(...)`, add extra `[CommandArgument(...)]` attributes, then call `ExecuteExportAsync(context, arguments, cancellationToken)` to reuse the base pipeline.

Implement query logic in:

- `GetRowsAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)`

## Excel import command base

For `.xlsx` imports, inherit `DataverseTools.Core.Excel.DataverseExcelImportCommandBase`.

The base class handles:

- `-Path`, `-SheetName`, `-StartRowNumber`, `-HasHeader` argument parsing
- OpenXML workbook/sheet reading
- shared string resolution (`SharedStringTablePart`)
- import loop + create calls

To add plugin-specific arguments, override `ExecuteAsync(...)`, add extra `[CommandArgument(...)]` attributes, then call `ExecuteImportAsync(context, arguments, cancellationToken)` to reuse the base pipeline.

Implement row mapping in:

- `MapRowToEntityAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)`
- `BuildImportRequestAsync(DataverseTools.Core.Data.ListRow row, bool hasHeader, ServiceClient serviceClient, CancellationToken cancellationToken)` (optional row-first hook; return `null` to skip row)

## IToolCommand properties

When implementing `IToolCommand`, you can control command behavior using these properties:

- **`SuppressProgressIndicator`** (default: `false`) - Set to `true` for UI commands or quick operations that shouldn't show elapsed time progress messages. Example: `Open-FastSearch`, `Open-MetadataExplorer`, `Open-AuditHistoryViewer`.

- **`RequiresActiveEnvironment`** (default: `true`) - Set to `false` for commands that don't need a Dataverse environment connection. The runtime skips the environment banner for these commands. Example: `List-Command`, `List-Environment`, `Add-Environment`, `Use-Environment`.

Example:

```csharp
public bool SuppressProgressIndicator => true;    // Don't show progress for UI commands
public bool RequiresActiveEnvironment => false;   // This command doesn't need an environment
```

## Optional command arguments

For an optional argument that must have a nonblank value when present, specify `RequiresExplicitValue = true` in its `[CommandArgument(...)]` attribute. This makes the runtime reject a bare option instead of treating it as a switch.

## Argument value completion (Tab)

For command-specific value suggestions (for example, `-Name <Tab>`), implement `IArgumentValueCompletionProvider` on your command.

The CLI merges:
- `[CommandArgument(..., AllowedValues = ...)]` values
- your command's `IArgumentValueCompletionProvider` suggestions

Example:

```csharp
using DataverseTools.Core.Runtime;

public sealed class InvokeDeploymentCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Invoke-Deployment";
    public string Description => "Runs a deployment profile.";
    public string Usage => "Usage: Invoke-Deployment -Profile <name> [-Stage <name>]";

    [CommandArgument("Profile", Required = true)]
    [CommandArgument("Stage")]
    public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        return Task.FromResult(0);
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        if (!argumentName.Equals("Profile", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        // Replace with your own source (file, API, plugin config, etc.)
        return ["dev", "test", "prod"];
    }
}
```

## Early-bound inspection

`context.EarlyBoundInspector.GetContextTypes(activeEnvironment)` returns `OrganizationServiceContext` implementations from configured assembly.
