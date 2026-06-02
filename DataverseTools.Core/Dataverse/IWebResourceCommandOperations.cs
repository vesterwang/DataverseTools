using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface IWebResourceCommandOperations
{
    Task<IReadOnlyDictionary<string, WebResourceSummary>> GetWebResourcesByNameAsync(
        ServiceClient connection,
        IReadOnlyCollection<string> names,
        CancellationToken cancellationToken);

    Task<Guid> CreateWebResourceAsync(
        ServiceClient connection,
        WebResourceUpsert webResource,
        string? solutionUniqueName,
        CancellationToken cancellationToken);

    Task UpdateWebResourceAsync(
        ServiceClient connection,
        Guid webResourceId,
        WebResourceUpsert webResource,
        CancellationToken cancellationToken);

    Task DeleteWebResourceAsync(ServiceClient connection, Guid webResourceId, CancellationToken cancellationToken);

    Task PublishWebResourcesAsync(ServiceClient connection, IReadOnlyCollection<Guid> webResourceIds, CancellationToken cancellationToken);
}
