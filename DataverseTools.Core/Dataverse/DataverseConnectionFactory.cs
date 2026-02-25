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

        return string.Join(Environment.NewLine, details);
    }

}
