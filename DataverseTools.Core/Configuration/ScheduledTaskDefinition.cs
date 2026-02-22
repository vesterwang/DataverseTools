namespace DataverseTools.Core.Configuration;

public sealed class ScheduledTaskDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string? Name { get; set; }
    public string CommandLine { get; set; } = string.Empty;
    public DateTimeOffset RunAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public int? IntervalMinutes { get; set; }
    public string Status { get; set; } = ScheduledTaskStatus.Pending;
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? LastRunUtc { get; set; }
    public int? LastExitCode { get; set; }
    public string? LastError { get; set; }
}