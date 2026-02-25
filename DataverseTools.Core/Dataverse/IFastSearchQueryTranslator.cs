using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface IFastSearchQueryTranslator
{
    Task<string> TranslateQueryAsync(
        ServiceClient connection,
        FastSearchQuery query,
        int pageNumber,
        int pageSize,
        string? pagingCookie,
        CancellationToken cancellationToken);
}