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

## Plugin deployment

1. Build your plugin DLL.
2. Copy it to `plugins` folder next to where CLI runs.
3. Start CLI and run `Get-Command`.

## Dataverse access inside command

Use `await context.GetOrCreateConnectionAsync(cancellationToken)`.

## Early-bound inspection

`context.EarlyBoundInspector.GetContextTypes(activeEnvironment)` returns `OrganizationServiceContext` implementations from configured assembly.
