using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface IFastSearchOperations
{
    Task<FastSearchPageResult> QueryPageAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        CancellationToken cancellationToken);
}
