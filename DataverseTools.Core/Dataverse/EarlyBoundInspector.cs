using System.Reflection;
using DataverseTools.Core.Abstractions;
using Microsoft.Xrm.Sdk.Client;

namespace DataverseTools.Core.Dataverse;

public sealed class EarlyBoundInspector
{
    public IReadOnlyCollection<Type> GetContextTypes(EnvironmentDefinition environment)
    {
        if (string.IsNullOrWhiteSpace(environment.EarlyBoundAssemblyPath) || !File.Exists(environment.EarlyBoundAssemblyPath))
        {
            return [];
        }

        var assembly = Assembly.LoadFrom(environment.EarlyBoundAssemblyPath);
        return assembly.GetTypes()
            .Where(type => typeof(OrganizationServiceContext).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .Where(type => string.IsNullOrWhiteSpace(environment.EarlyBoundNamespace)
                || string.Equals(type.Namespace, environment.EarlyBoundNamespace, StringComparison.Ordinal))
            .ToArray();
    }
}
