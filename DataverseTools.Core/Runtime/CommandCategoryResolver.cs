namespace DataverseTools.Core.Runtime;

public static class CommandCategoryResolver
{
    private const string GeneralCategory = "General";

    public static string GetCategory(this IToolCommand command)
    {
        return GetCategory(command.GetType());
    }

    public static bool IsPluginCategory(string category)
    {
        return category.StartsWith("Plugins.", StringComparison.OrdinalIgnoreCase);
    }

    public static string GetCategory(Type commandType)
    {
        var commandNamespace = commandType.Namespace;
        if (string.IsNullOrWhiteSpace(commandNamespace))
        {
            return GeneralCategory;
        }

        // If the command is a plugin (child of IToolCommand, not built-in), categorize as Plugins.{lastNamespaceSegment}
        var baseType = typeof(IToolCommand);
        if (baseType.IsAssignableFrom(commandType) && commandType != baseType && commandNamespace.Contains("Plugin"))
        {
            var lastSegment = commandNamespace.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return string.IsNullOrWhiteSpace(lastSegment)
                ? "Plugins.General"
                : $"Plugins.{lastSegment}";
        }

        const string marker = ".Commands.";
        var markerIndex = commandNamespace.IndexOf(marker, StringComparison.Ordinal);
        if (markerIndex >= 0)
        {
            var remainder = commandNamespace[(markerIndex + marker.Length)..];
            if (string.IsNullOrWhiteSpace(remainder))
            {
                return GeneralCategory;
            }

            var category = remainder.Split('.', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            return string.IsNullOrWhiteSpace(category)
                ? GeneralCategory
                : category;
        }

        if (commandNamespace.EndsWith(".Commands", StringComparison.Ordinal))
        {
            return "Commands";
        }

        return GeneralCategory;
    }
}
