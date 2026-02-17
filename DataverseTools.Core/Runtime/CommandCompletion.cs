using System.Reflection;

namespace DataverseTools.Core.Runtime;

public static class CommandCompletion
{
    public static IReadOnlyList<string> GetCommandMatches(IEnumerable<IToolCommand> commands, string? prefix)
    {
        var normalizedPrefix = (prefix ?? string.Empty).Trim();

        return commands
            .Select(command => command.Name)
            .Where(name => string.IsNullOrWhiteSpace(normalizedPrefix)
                || name.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public static IReadOnlyList<string> GetArgumentMatches(IToolCommand command, string? prefix)
    {
        return GetArgumentMatches(command, prefix, null);
    }

    public static IReadOnlyList<string> GetArgumentMatches(IToolCommand command, string? prefix, IReadOnlySet<string>? assignedKeys)
    {
        var normalizedPrefix = (prefix ?? string.Empty).Trim();

        var executeMethod = command.GetType().GetMethod(nameof(IToolCommand.ExecuteAsync), BindingFlags.Instance | BindingFlags.Public);
        if (executeMethod is null)
        {
            return [];
        }

        var definitions = GetArgumentDefinitions(executeMethod);
        var assigned = assignedKeys ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var argumentNames = definitions
            .Where(definition => !definition.AllNames.Any(name => assigned.Contains(name)))
            .SelectMany(definition => definition.AllNames)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Where(name => string.IsNullOrWhiteSpace(normalizedPrefix)
                || name.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return argumentNames;
    }

    private static IReadOnlyList<ArgumentDefinition> GetArgumentDefinitions(MethodInfo executeMethod)
    {
        return executeMethod
            .GetCustomAttributes<CommandArgumentAttribute>(inherit: true)
            .Select(attribute => new ArgumentDefinition(attribute.Name, attribute.Aliases ?? []))
            .Where(definition => definition.AllNames.Any(name => !string.IsNullOrWhiteSpace(name)))
            .ToArray();
    }

    private sealed record ArgumentDefinition(string Name, IReadOnlyList<string> Aliases)
    {
        public IReadOnlyList<string> AllNames => new[] { Name }.Concat(Aliases).ToArray();
    }
}
