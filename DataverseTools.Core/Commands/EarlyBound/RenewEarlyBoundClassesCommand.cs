using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.EarlyBound;

public sealed class RenewEarlyBoundClassesCommand : IToolCommand
{
    private readonly GenerateEarlyBoundClassesCommand generateCommand = new();

    public string Name => "Renew-EarlyBoundClasses";
    public string Description => "Alias of Generate-EarlyBoundClasses for renewing early-bound classes.";
    public string Usage => "Usage: Renew-EarlyBoundClasses";

    public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var mergedArguments = new Dictionary<string, string>(arguments, StringComparer.OrdinalIgnoreCase)
        {
            ["Force"] = "true"
        };

        return generateCommand.ExecuteAsync(context, mergedArguments, cancellationToken);
    }
}
