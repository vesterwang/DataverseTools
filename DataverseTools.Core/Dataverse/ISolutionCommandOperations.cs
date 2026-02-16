using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Dataverse;

public interface ISolutionCommandOperations
{
    Task<IReadOnlyCollection<SolutionSummary>> ListSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken);
    Task<SolutionSummary?> GetSolutionAsync(ServiceClient connection, string uniqueName, CancellationToken cancellationToken);
    Task<byte[]> ExportSolutionAsync(ServiceClient connection, string uniqueName, bool managed, CancellationToken cancellationToken);
    Task ImportSolutionAsync(
        ServiceClient connection,
        byte[] package,
        bool overwriteUnmanagedCustomizations,
        bool publishWorkflows,
        bool holdingSolution,
        CancellationToken cancellationToken);
}
