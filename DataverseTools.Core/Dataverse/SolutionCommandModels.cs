namespace DataverseTools.Core.Dataverse;

public sealed record SolutionSummary(
    Guid SolutionId,
    string UniqueName,
    string FriendlyName,
    string Version,
    bool IsManaged,
    bool IsVisible,
    DateTimeOffset? ModifiedOn = null);
