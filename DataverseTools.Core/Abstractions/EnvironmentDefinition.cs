namespace DataverseTools.Core.Abstractions;

public sealed class EnvironmentDefinition
{
    public required string Name { get; init; }
    public required string Url { get; init; }
    public string? ConnectionString { get; init; }
    public string? AuthType { get; init; }
    public string? ClientId { get; init; }
    public string? ClientSecret { get; init; }
    public string? TenantId { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public string? CertificateThumbprint { get; init; }
    public string? EarlyBoundAssemblyPath { get; init; }
    public string? EarlyBoundNamespace { get; init; }
    public EarlyBoundGenerationProfile EarlyBoundGeneration { get; set; } = new();
}
