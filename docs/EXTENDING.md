# Extending DataverseTools

Create a class library that references `DataverseTools.Core` and implement `IToolModule`.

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

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            await context.Output.WriteLineAsync("Hello from plugin");
            return 0;
        }
    }
}
```

## New plugin project example

Create a new plugin project and add one command:

```powershell
dotnet new classlib -n DataverseTools.Plugin.MyTools -f net8.0
dotnet add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj reference DataverseTools.Core/DataverseTools.Core.csproj
dotnet sln DataverseTools.sln add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj
```

Add `MyToolsModule.cs`:

```csharp
using DataverseTools.Core.Runtime;

namespace DataverseTools.Plugin.MyTools;

public sealed class MyToolsModule : IToolModule
{
    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new GetPluginHealthCommand();
    }

    private sealed class GetPluginHealthCommand : IToolCommand
    {
        public string Name => "Get-PluginHealth";
        public string Description => "Checks plugin wiring and active environment selection.";
        public string Category => "Plugin";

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
}
```

Build and copy the plugin DLL to `plugins` folder, then run `Get-Command -Category Plugin`.

## Plugin deployment

1. Build your plugin DLL.
2. Copy it to `plugins` folder next to where CLI runs.
3. Start CLI and run `Get-Command`.

## Dataverse access inside command

Use `await context.GetOrCreateConnectionAsync(cancellationToken)`.

## Early-bound inspection

`context.EarlyBoundInspector.GetContextTypes(activeEnvironment)` returns `OrganizationServiceContext` implementations from configured assembly.
