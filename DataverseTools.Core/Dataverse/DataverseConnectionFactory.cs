using System.Text;
using DataverseTools.Core.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseConnectionFactory : IConnectionFactory
{
    public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
    {
        var connectionString = BuildConnectionString(environment);
        ServiceClient serviceClient;
        try
        {
            serviceClient = new ServiceClient(connectionString);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(BuildExceptionDiagnostics(connectionString, exception), exception);
        }

        if (!serviceClient.IsReady)
        {
            var diagnostics = BuildDiagnostics(serviceClient, connectionString);
            throw new InvalidOperationException(diagnostics);
        }

        return Task.FromResult(serviceClient);
    }

    private static string BuildConnectionString(EnvironmentDefinition environment)
    {
        if (!string.IsNullOrWhiteSpace(environment.ConnectionString))
        {
            return NormalizeConnectionString(environment.ConnectionString);
        }

        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(environment.AuthType))
        {
            builder.Append($"AuthType={environment.AuthType};");
        }

        builder.Append($"Url={environment.Url};");

        if (!string.IsNullOrWhiteSpace(environment.ClientId))
        {
            builder.Append($"ClientId={environment.ClientId};");
        }

        if (!string.IsNullOrWhiteSpace(environment.ClientSecret))
        {
            builder.Append($"ClientSecret={environment.ClientSecret};");
        }

        if (!string.IsNullOrWhiteSpace(environment.TenantId))
        {
            builder.Append($"TenantId={environment.TenantId};");
        }

        if (!string.IsNullOrWhiteSpace(environment.Username))
        {
            builder.Append($"Username={environment.Username};");
        }

        if (!string.IsNullOrWhiteSpace(environment.Password))
        {
            builder.Append($"Password={environment.Password};");
        }

        if (!string.IsNullOrWhiteSpace(environment.CertificateThumbprint))
        {
            builder.Append($"Thumbprint={environment.CertificateThumbprint};");
        }

        return NormalizeConnectionString(builder.ToString());
    }

    private static string BuildDiagnostics(ServiceClient serviceClient, string connectionString)
    {
        var details = new List<string>
        {
            "Failed to connect to Dataverse."
        };

        if (!string.IsNullOrWhiteSpace(serviceClient.LastError))
        {
            details.Add($"SDK error: {serviceClient.LastError}");
        }

        if (serviceClient.LastException is not null)
        {
            details.Add($"Exception: {serviceClient.LastException.Message}");
        }

        var parsed = ParseConnectionString(connectionString);
        var authType = parsed.TryGetValue("AuthType", out var authTypeValue) ? authTypeValue : "<unspecified>";
        details.Add($"AuthType: {authType}");

        var hasClientId = parsed.ContainsKey("ClientId") || parsed.ContainsKey("AppId");
        var hasUrl = parsed.ContainsKey("Url");
        if (!hasUrl)
        {
            details.Add("Missing Url in connection settings.");
        }

        if (authType.Equals("OAuth", StringComparison.OrdinalIgnoreCase))
        {
            var hasUsername = parsed.ContainsKey("Username") || parsed.ContainsKey("UserName");
            var hasPassword = parsed.ContainsKey("Password");
            var hasRedirectUri = parsed.ContainsKey("RedirectUri");
            var hasAppId = parsed.ContainsKey("AppId");

            if (!hasClientId && !hasAppId)
            {
                details.Add("OAuth requires AppId (or ClientId).");
            }

            if (!hasRedirectUri)
            {
                details.Add("OAuth usually requires RedirectUri for public client auth.");
            }

            if (hasUsername && !hasPassword)
            {
                details.Add("Username was provided without Password. Add Password or switch to modern auth flow (ClientSecret/Certificate). ");
            }
        }

        details.Add("Tip: use Add-Environment with a full quoted -ConnectionString and no spaces before key names.");
        return string.Join(Environment.NewLine, details);
    }

    private static string BuildExceptionDiagnostics(string connectionString, Exception exception)
    {
        var parsed = ParseConnectionString(connectionString);
        var authType = parsed.TryGetValue("AuthType", out var authTypeValue) ? authTypeValue : "<unspecified>";

        var details = new List<string>
        {
            "Failed to connect to Dataverse.",
            $"Exception: {exception.Message}",
            $"AuthType: {authType}"
        };

        if (authType.Equals("OAuth", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("For popup login, use AppId + RedirectUri and no Password/ClientSecret.");
            details.Add("Ensure the Entra app registration allows public client flows and has the redirect URI configured.");
            details.Add("MSAL OS browser flow requires loopback redirect URI (http://localhost), not app:// URI.");
        }

        return string.Join(Environment.NewLine, details);
    }

    private static string NormalizeConnectionString(string connectionString)
    {
        var parsed = ParseConnectionString(connectionString);
        if (parsed.Count == 0)
        {
            return connectionString.Trim();
        }

        NormalizeForInteractiveOAuth(parsed);

        var normalized = new List<string>();
        foreach (var (rawKey, value) in parsed)
        {
            var canonicalKey = rawKey switch
            {
                "UserName" => "Username",
                _ => rawKey
            };

            normalized.Add($"{canonicalKey}={value}");
        }

        return string.Join(';', normalized) + ";";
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

    private static Dictionary<string, string> ParseConnectionString(string connectionString)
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
}
