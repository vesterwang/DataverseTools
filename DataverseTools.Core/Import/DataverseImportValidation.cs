namespace DataverseTools.Core.Import;

public static class DataverseImportValidation
{
    public static void EnsureRequiredColumns(
        bool hasHeader,
        IReadOnlyList<string> headers,
        IReadOnlyList<string> requiredColumns)
    {
        if (!hasHeader || requiredColumns.Count == 0)
        {
            return;
        }

        var headerSet = new HashSet<string>(headers, StringComparer.OrdinalIgnoreCase);
        var missing = requiredColumns
            .Where(column => !headerSet.Contains(column))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (missing.Length == 0)
        {
            return;
        }

        var qualifier = missing.Length == 1 ? "column" : "columns";
        throw new InvalidOperationException($"Missing required {qualifier}: {string.Join(", ", missing)}");
    }
}