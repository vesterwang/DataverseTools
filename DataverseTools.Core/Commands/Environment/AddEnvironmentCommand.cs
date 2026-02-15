using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class AddEnvironmentCommand : IToolCommand
{
    public string Name => "Add-Environment";
    public string Description => "Adds or updates an environment in local configuration.";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue("Name", out var name) || string.IsNullOrWhiteSpace(name)
            || !arguments.TryGetValue("Url", out var url) || string.IsNullOrWhiteSpace(url))
        {
            await context.Output.WriteLineAsync("Usage: Add-Environment -Name <name> -Url <url> [-ConnectionString <value>] [-EarlyBoundAssemblyPath <path>] [-EarlyBoundNamespace <namespace>]");
            return 1;
        }

        var incoming = BuildEnvironment(arguments, name, url);
        var existing = context.Configuration.Environments.FirstOrDefault(env => env.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            context.Configuration.Environments.Add(incoming);
        }
        else
        {
            context.Configuration.Environments.Remove(existing);
            context.Configuration.Environments.Add(incoming);
        }

        await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
        await context.Output.WriteLineAsync($"Environment '{name}' saved.");
        return 0;
    }

    private static EnvironmentDefinition BuildEnvironment(IReadOnlyDictionary<string, string> arguments, string name, string url)
    {
        arguments.TryGetValue("ConnectionString", out var connectionString);
        arguments.TryGetValue("AuthType", out var authType);
        arguments.TryGetValue("ClientId", out var clientId);
        arguments.TryGetValue("ClientSecret", out var clientSecret);
        arguments.TryGetValue("TenantId", out var tenantId);
        arguments.TryGetValue("Username", out var username);
        arguments.TryGetValue("Password", out var password);
        arguments.TryGetValue("CertificateThumbprint", out var certificateThumbprint);
        arguments.TryGetValue("EarlyBoundAssemblyPath", out var earlyBoundAssemblyPath);
        arguments.TryGetValue("EarlyBoundNamespace", out var earlyBoundNamespace);

        return new EnvironmentDefinition
        {
            Name = name,
            Url = url,
            ConnectionString = connectionString,
            AuthType = authType,
            ClientId = clientId,
            ClientSecret = clientSecret,
            TenantId = tenantId,
            Username = username,
            Password = password,
            CertificateThumbprint = certificateThumbprint,
            EarlyBoundAssemblyPath = earlyBoundAssemblyPath,
            EarlyBoundNamespace = earlyBoundNamespace
        };
    }
}
