namespace DataverseTools.Core.Configuration;

public static class ScheduledTaskStatus
{
    public const string Pending = "Pending";
    public const string Running = "Running";
    public const string Completed = "Completed";
    public const string Canceled = "Canceled";
    public const string Failed = "Failed";

    public static readonly string[] All =
    [
        Pending,
        Running,
        Completed,
        Canceled,
        Failed
    ];
}