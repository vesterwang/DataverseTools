namespace DataverseTools.Core.Dataverse;

public sealed record WebResourceSummary(
    Guid WebResourceId,
    string Name,
    string DisplayName,
    int TypeCode,
    string Content);

public sealed record WebResourceUpsert(
    string Name,
    string DisplayName,
    int TypeCode,
    string Content);
