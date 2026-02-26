namespace DataverseTools.Core.Dataverse;

public static class DataverseConnectionStringNormalizer
{
    public static string Normalize(string connectionString)
    {
        var parsed = Parse(connectionString);
        if (parsed.Count == 0)
        {
            return connectionString.Trim();
        }

        NormalizeForInteractiveOAuth(parsed);
        NormalizeServiceUriParameter(parsed);

        var normalized = new List<string>();
        foreach (var (rawKey, value) in parsed)
        {
            var canonicalKey = rawKey switch
            {
                "UserName" => "Username",
                "Url" => "ServiceUri",
                _ => rawKey
            };

            normalized.Add($"{canonicalKey}={value}");
        }

        return string.Join(';', normalized) + ";";
    }

    public static Dictionary<string, string> Parse(string connectionString)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var entries = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var entry in entries)
        {
            var separatorIndex = entry.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = entry[..separatorIndex].Trim();
            var value = entry[(separatorIndex + 1)..].Trim();
            if (key.Length == 0)
            {
                continue;
            }

            result[key] = value;
        }

        return result;
    }

    private static void NormalizeForInteractiveOAuth(IDictionary<string, string> parsed)
    {
        var authType = parsed.TryGetValue("AuthType", out var authTypeValue)
            ? authTypeValue
            : string.Empty;

        if (!authType.Equals("OAuth", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (parsed.TryGetValue("ClientId", out var clientId) && !parsed.ContainsKey("AppId"))
        {
            parsed["AppId"] = clientId;
        }

        var hasPassword = parsed.ContainsKey("Password");
        var hasClientSecret = parsed.ContainsKey("ClientSecret");
        var hasThumbprint = parsed.ContainsKey("Thumbprint") || parsed.ContainsKey("CertificateThumbprint");

        var needsInteractivePrompt = !hasPassword && !hasClientSecret && !hasThumbprint;
        if (!needsInteractivePrompt)
        {
            return;
        }

        parsed["LoginPrompt"] = "Always";

        if (!parsed.TryGetValue("RedirectUri", out var redirectUri)
            || !redirectUri.StartsWith("http://localhost", StringComparison.OrdinalIgnoreCase))
        {
            parsed["RedirectUri"] = "http://localhost";
        }

        if (parsed.ContainsKey("Username") && !parsed.ContainsKey("UserName"))
        {
            parsed.Remove("Username");
        }
        else if (parsed.ContainsKey("UserName"))
        {
            parsed.Remove("UserName");
        }
    }

    private static void NormalizeServiceUriParameter(IDictionary<string, string> parsed)
    {
        // Url and ServiceUri are equivalent - normalize to ServiceUri for consistency
        if (parsed.TryGetValue("Url", out var url) && !parsed.ContainsKey("ServiceUri"))
        {
            parsed["ServiceUri"] = url;
        }

        // Remove Url since we've normalized to ServiceUri
        parsed.Remove("Url");
    }
}