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

        var baseType = typeof(IToolCommand);
        // If the command is a plugin (not in the same assembly as IToolCommand), categorize as Plugins.{lastNamespaceSegment}
        if (baseType.IsAssignableFrom(commandType) && commandType != baseType && commandType.Assembly != baseType.Assembly)
        {
            var lastSegment = commandNamespace.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return string.IsNullOrWhiteSpace(lastSegment)
                ? "Plugins.General"
                : $"Plugins.{lastSegment}";
        }

        // Built-in commands: category is last namespace segment
        if (commandType.Assembly == baseType.Assembly)
        {
            var lastSegment = commandNamespace.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return string.IsNullOrWhiteSpace(lastSegment) ? GeneralCategory : lastSegment;
        }

        // Fallback: use last namespace segment as category
        var fallbackSegment = commandNamespace.Split('.', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
        return string.IsNullOrWhiteSpace(fallbackSegment) ? GeneralCategory : fallbackSegment;
    }
}
