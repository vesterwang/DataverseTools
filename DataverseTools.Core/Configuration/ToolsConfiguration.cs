using DataverseTools.Core.Abstractions;

namespace DataverseTools.Core.Configuration;

public sealed class ToolsConfiguration
{
    public List<EnvironmentDefinition> Environments { get; init; } = [];
    public List<string> DisabledCommands { get; init; } = [];
    public List<ScheduledTaskDefinition> ScheduledTasks { get; init; } = [];
    public string? EarlyBoundToolPath { get; set; }
    public string? ActiveEnvironmentName { get; set; }
}
