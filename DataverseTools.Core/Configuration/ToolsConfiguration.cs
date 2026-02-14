using DataverseTools.Core.Abstractions;

namespace DataverseTools.Core.Configuration;

public sealed class ToolsConfiguration
{
    public List<EnvironmentDefinition> Environments { get; init; } = [];
}
