using System.Reflection;

namespace DataverseTools.Core.Runtime;

public static class CommandCompletion
{
    public static IReadOnlyList<string> GetCommandMatches(IEnumerable<IToolCommand> commands, string? prefix)
    {
        var normalizedPrefix = (prefix ?? string.Empty).Trim();

        var commandNames = commands
            .Select(command => command.Name)
            .ToArray();

        if (string.IsNullOrWhiteSpace(normalizedPrefix))
        {
            return commandNames
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        var prefixMatches = commandNames
            .Where(name => name.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (prefixMatches.Length > 0)
        {
            return prefixMatches;
        }

        return commandNames
            .Where(name => name.Contains(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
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
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (string.IsNullOrWhiteSpace(normalizedPrefix))
        {
            return argumentNames
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        var prefixMatches = argumentNames
            .Where(name => name.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (prefixMatches.Length > 0)
        {
            return prefixMatches;
        }

        return argumentNames
            .Where(name => name.Contains(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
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
