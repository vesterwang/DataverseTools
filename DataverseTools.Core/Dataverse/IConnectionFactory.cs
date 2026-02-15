using DataverseTools.Core.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface IConnectionFactory
{
    Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken);
}
