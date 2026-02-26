using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Core;

public sealed class InvokeBatchCommand : IToolCommand
{
    public string Name => "Invoke-Batch";
    public string Description => "Executes multiple CLI commands from a script file.";
    public string Usage => "Usage: Invoke-Batch -Path <scriptPath> [-ContinueOnError <true|false>] [-WhatIf <true|false>]";
    public bool RequiresActiveEnvironment => false;

    [CommandArgument("Path", Required = true)]
    [CommandArgument("ContinueOnError", ValueType = typeof(bool))]
    [CommandArgument("WhatIf", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var path, "Path");
        var continueOnError = arguments.TryGetValue<bool>(out var continueOnErrorValue, "ContinueOnError") && continueOnErrorValue;
        var whatIf = arguments.TryGetValue<bool>(out var whatIfValue, "WhatIf") && whatIfValue;

        if (!File.Exists(path))
        {
            await context.Output.WriteLineAsync($"Batch script '{path}' not found.");
            return 1;
        }

        var lines = await File.ReadAllLinesAsync(path, cancellationToken);
        var total = 0;
        var succeeded = 0;
        var failed = 0;

        for (var lineIndex = 0; lineIndex < lines.Length; lineIndex++)
        {
            var commandLine = lines[lineIndex].Trim();
            if (string.IsNullOrWhiteSpace(commandLine) || commandLine.StartsWith('#'))
            {
                continue;
            }

            total++;
            await context.Output.WriteLineAsync($"[{total}] {commandLine}");

            if (whatIf)
            {
                continue;
            }

            var exitCode = await context.ExecuteCommandLineAsync(commandLine, cancellationToken);
            if (exitCode == 0)
            {
                succeeded++;
                continue;
            }

            failed++;
            if (!continueOnError)
            {
                await context.Output.WriteLineAsync($"Batch stopped at step {total} with exit code {exitCode}.");
                await context.Output.WriteLineAsync($"Batch summary: total={total}, succeeded={succeeded}, failed={failed}");
                return 1;
            }
        }

        if (whatIf)
        {
            await context.Output.WriteLineAsync($"WhatIf summary: total={total}, executed=0, failed=0");
            return 0;
        }

        await context.Output.WriteLineAsync($"Batch summary: total={total}, succeeded={succeeded}, failed={failed}");
        return failed == 0 ? 0 : 1;
    }
}
