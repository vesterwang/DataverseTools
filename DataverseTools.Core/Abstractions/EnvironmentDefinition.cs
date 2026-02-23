namespace DataverseTools.Core.Abstractions;

public sealed class EnvironmentDefinition
{
    public required string Name { get; init; }
    public string? ConnectionString { get; init; }
    public string? EarlyBoundAssemblyPath { get; init; }
    public string? EarlyBoundNamespace { get; init; }
    public EarlyBoundGenerationProfile EarlyBoundGeneration { get; set; } = new();
}
