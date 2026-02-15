namespace DataverseTools.Core.Abstractions;

public sealed class EarlyBoundGenerationProfile
{
    public string? OutputFile { get; set; }
    public string? ToolPath { get; set; }
    public string? Namespace { get; set; }
    public string? ServiceContextName { get; set; }
    public string? EntityNamesFilter { get; set; }
    public bool GenerateGlobalOptionSets { get; set; }
}