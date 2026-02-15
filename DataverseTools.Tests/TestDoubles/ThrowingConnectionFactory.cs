using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Dataverse;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Tests.TestDoubles;

internal sealed class ThrowingConnectionFactory : IConnectionFactory
{
    public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken)
    {
        throw new InvalidOperationException("Connection should not be invoked in this test.");
    }
}
