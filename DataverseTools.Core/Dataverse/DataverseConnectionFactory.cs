using DataverseTools.Core.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseConnectionFactory : IConnectionFactory
{
    public async Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connectionString = BuildConnectionString(environment);

        ServiceClient serviceClient;
        try
        {
            serviceClient = await Task
                .Run(() => new ServiceClient(connectionString), CancellationToken.None)
                .WaitAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            throw new InvalidOperationException(BuildExceptionDiagnostics(connectionString, exception), exception);
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (!serviceClient.IsReady)
        {
            var diagnostics = BuildDiagnostics(serviceClient, connectionString);
            throw new InvalidOperationException(diagnostics);
        }

        return serviceClient;
    }

    private static string BuildConnectionString(EnvironmentDefinition environment)
    {
        if (string.IsNullOrWhiteSpace(environment.ConnectionString))
        {
            throw new InvalidOperationException("No connection string configured for the active environment.");
        }

        return DataverseConnectionStringNormalizer.Normalize(environment.ConnectionString);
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

        var parsed = DataverseConnectionStringNormalizer.Parse(connectionString);
        var authType = parsed.TryGetValue("AuthType", out var authTypeValue) ? authTypeValue : "<unspecified>";
        details.Add($"AuthType: {authType}");

        var hasClientId = parsed.ContainsKey("ClientId") || parsed.ContainsKey("AppId");
        var hasUrl = parsed.ContainsKey("ServiceUri") || parsed.ContainsKey("Url");
        if (!hasUrl)
        {
            details.Add("Missing ServiceUri or Url in connection settings.");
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
                details.Add("Username was provided without Password. Add Password or switch to modern auth flow (ClientSecret/Certificate).");
            }
        }
        else if (authType.Equals("ClientSecret", StringComparison.OrdinalIgnoreCase))
        {
            var hasClientSecret = parsed.ContainsKey("ClientSecret");
            var hasTenantId = parsed.ContainsKey("TenantId");

            if (!hasClientId)
            {
                details.Add("ClientSecret auth requires ClientId.");
            }

            if (!hasClientSecret)
            {
                details.Add("ClientSecret auth requires ClientSecret parameter.");
            }

            if (!hasTenantId)
            {
                details.Add("ClientSecret auth requires TenantId.");
            }
        }
        else if (authType.Equals("Certificate", StringComparison.OrdinalIgnoreCase))
        {
            var hasThumbprint = parsed.ContainsKey("Thumbprint");
            var hasCertThumbprint = parsed.ContainsKey("CertificateThumbprint");
            var hasStoreName = parsed.ContainsKey("CertificateStoreName");
            var hasTenantId = parsed.ContainsKey("TenantId");

            if (!hasClientId)
            {
                details.Add("Certificate auth requires ClientId.");
            }

            if (!hasThumbprint && !hasCertThumbprint)
            {
                details.Add("Certificate auth requires Thumbprint or CertificateThumbprint.");
            }

            if (!hasTenantId)
            {
                details.Add("Certificate auth requires TenantId.");
            }

            if (hasCertThumbprint && !hasStoreName)
            {
                details.Add("CertificateThumbprint usually requires CertificateStoreName (e.g., 'My').");
            }
        }
        else if (authType.Equals("AD", StringComparison.OrdinalIgnoreCase))
        {
            var hasUsername = parsed.ContainsKey("Username");
            var hasPassword = parsed.ContainsKey("Password");
            var hasDomain = parsed.ContainsKey("Domain");

            if (!hasDomain)
            {
                details.Add("AD auth requires Domain parameter.");
            }

            if (!hasUsername || !hasPassword)
            {
                details.Add("AD auth requires Username and Password (or use integrated Windows auth with current user).");
            }
        }
        else if (authType.Equals("IFD", StringComparison.OrdinalIgnoreCase))
        {
            var hasUsername = parsed.ContainsKey("Username");
            var hasPassword = parsed.ContainsKey("Password");
            var hasDomain = parsed.ContainsKey("Domain");

            if (!hasUsername || !hasPassword)
            {
                details.Add("IFD auth requires Username and Password.");
            }

            if (!hasDomain)
            {
                details.Add("IFD auth may require Domain parameter.");
            }
        }
        else if (authType.Equals("Office365", StringComparison.OrdinalIgnoreCase))
        {
            var hasUsername = parsed.ContainsKey("Username");
            var hasPassword = parsed.ContainsKey("Password");

            if (!hasUsername || !hasPassword)
            {
                details.Add("Office365 auth requires Username and Password.");
            }

            details.Add("Note: Office365 auth type is legacy. Consider using OAuth for modern authentication.");
        }

        details.Add("Tip: use Add-Environment with a full quoted -ConnectionString and no spaces before key names.");
        return string.Join(Environment.NewLine, details);
    }

    private static string BuildExceptionDiagnostics(string connectionString, Exception exception)
    {
        var parsed = DataverseConnectionStringNormalizer.Parse(connectionString);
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
        else if (authType.Equals("ClientSecret", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("Ensure the ClientId, ClientSecret, and TenantId are correct.");
            details.Add("Verify the service principal has appropriate permissions in Dataverse.");
            details.Add("Check that the application has 'Dynamics CRM' API permissions in Entra ID.");
        }
        else if (authType.Equals("Certificate", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("Ensure the certificate is installed in the correct store (e.g., 'My' in CurrentUser or LocalMachine).");
            details.Add("Verify the Thumbprint matches the certificate exactly (no spaces or special characters).");
            details.Add("Check that the certificate has a private key and is not expired.");
            details.Add("Ensure the service principal has appropriate permissions in Dataverse.");
        }
        else if (authType.Equals("AD", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("Active Directory authentication is for on-premises deployments only.");
            details.Add("Verify the Domain, Username, and Password are correct.");
            details.Add("Check network connectivity to the on-premises server.");
        }
        else if (authType.Equals("IFD", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("Internet-Facing Deployment authentication is for on-premises deployments exposed to internet.");
            details.Add("Verify the Url points to the IFD endpoint.");
            details.Add("Check that Username, Password, and Domain (if required) are correct.");
        }
        else if (authType.Equals("Office365", StringComparison.OrdinalIgnoreCase))
        {
            details.Add("Office365 auth type is legacy and may not work with modern Dataverse environments.");
            details.Add("Consider migrating to OAuth authentication with modern credentials.");
            details.Add("Verify Username and Password are correct if still using this auth type.");
        }

        return string.Join(Environment.NewLine, details);
    }

}
