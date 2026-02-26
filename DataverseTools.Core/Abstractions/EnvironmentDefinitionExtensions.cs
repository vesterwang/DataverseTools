namespace DataverseTools.Core.Abstractions;

public static class EnvironmentDefinitionExtensions
{
    public static string GetDisplayUrl(this EnvironmentDefinition environment)
    {
        // Check for both "Url" and "ServiceUri" since connection strings are normalized to use "ServiceUri"
        if (TryGetConnectionStringValue(environment.ConnectionString, "Url", out var url))
        {
            return url;
        }

        if (TryGetConnectionStringValue(environment.ConnectionString, "ServiceUri", out var serviceUri))
        {
            return serviceUri;
        }

        return "<url unavailable>";
    }

    public static string? GetUrl(this EnvironmentDefinition environment)
    {
        return TryGetConnectionStringValue(environment.ConnectionString, "Url", out var url)
            ? url
            : null;
    }

    private static bool TryGetConnectionStringValue(string? connectionString, string key, out string value)
    {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return false;
        }

        var entries = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var entry in entries)
        {
            var separatorIndex = entry.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var currentKey = entry[..separatorIndex].Trim();
            if (!currentKey.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var parsedValue = entry[(separatorIndex + 1)..].Trim();
            if (string.IsNullOrWhiteSpace(parsedValue))
            {
                return false;
            }

            value = parsedValue;
            return true;
        }

        return false;
    }
}
