using System.Reflection;

namespace DataverseTools.Core.Runtime;

public static class CommandArgumentValueCompletion
{
    public static IReadOnlyList<string> GetArgumentValueMatches(
        CommandContext context,
        IToolCommand command,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        ArgumentDefinition? definition = null;
        var executeMethod = command.GetType().GetMethod(nameof(IToolCommand.ExecuteAsync), BindingFlags.Instance | BindingFlags.Public);
        if (executeMethod is not null)
        {
            definition = GetArgumentDefinitions(executeMethod)
                .FirstOrDefault(candidate => candidate.AllNames.Any(name => name.Equals(argumentName, StringComparison.OrdinalIgnoreCase)));
        }

        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (definition is not null)
        {
            foreach (var allowedValue in definition.AllowedValues)
            {
                if (!string.IsNullOrWhiteSpace(allowedValue))
                {
                    candidates.Add(allowedValue);
                }
            }

            if (definition.ValueType == typeof(bool))
            {
                candidates.Add(bool.TrueString.ToLowerInvariant());
                candidates.Add(bool.FalseString.ToLowerInvariant());
            }
        }

        if (command is IArgumentValueCompletionProvider completionProvider)
        {
            foreach (var candidate in completionProvider.GetArgumentValueSuggestions(context, argumentName, assignedArguments, prefix))
            {
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    candidates.Add(candidate);
                }
            }
        }

        return FilterAndSort(candidates, prefix);
    }

    private static IReadOnlyList<string> FilterAndSort(IEnumerable<string> candidates, string? prefix)
    {
        var normalizedPrefix = (prefix ?? string.Empty).Trim();
        var all = candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (all.Length == 0)
        {
            return [];
        }

        if (string.IsNullOrWhiteSpace(normalizedPrefix))
        {
            return all
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        var prefixMatches = all
            .Where(value => value.StartsWith(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (prefixMatches.Length > 0)
        {
            return prefixMatches;
        }

        return all
            .Where(value => value.Contains(normalizedPrefix, StringComparison.OrdinalIgnoreCase))
            .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static IReadOnlyList<ArgumentDefinition> GetArgumentDefinitions(MethodInfo executeMethod)
    {
        return executeMethod
            .GetCustomAttributes<CommandArgumentAttribute>(inherit: true)
            .Select(attribute => new ArgumentDefinition(attribute.Name, attribute.Aliases ?? [], attribute.AllowedValues ?? [], attribute.ValueType))
            .Where(definition => definition.AllNames.Any(name => !string.IsNullOrWhiteSpace(name)))
            .ToArray();
    }

    private sealed record ArgumentDefinition(string Name, IReadOnlyList<string> Aliases, IReadOnlyList<string> AllowedValues, Type ValueType)
    {
        public IReadOnlyList<string> AllNames => new[] { Name }.Concat(Aliases).ToArray();
    }
}
