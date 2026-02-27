using DataverseTools.Core.Runtime;
using System.Diagnostics;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenSessionLogCommand : IToolCommand
{
    private readonly ILogFileLocator logFileLocator;
    private readonly IFileOpener fileOpener;

    public interface ILogFileLocator
    {
        string? GetLatestLogFilePath();
        string GetLogsDirectoryPath();
    }

    public interface IFileOpener
    {
        void Open(string path);
    }

    private sealed class DefaultLogFileLocator : ILogFileLocator
    {
        public string? GetLatestLogFilePath()
        {
            var logsDirectoryPath = GetLogsDirectoryPath();
            if (!Directory.Exists(logsDirectoryPath))
            {
                return null;
            }

            return Directory
                .EnumerateFiles(logsDirectoryPath, "dataverse-tools-*.log", SearchOption.TopDirectoryOnly)
                .OrderByDescending(Path.GetFileName, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }

        public string GetLogsDirectoryPath()
        {
            return Path.Combine(System.Environment.CurrentDirectory, "logs");
        }
    }

    private sealed class ShellFileOpener : IFileOpener
    {
        public void Open(string path)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
    }

    public OpenSessionLogCommand()
        : this(new DefaultLogFileLocator(), new ShellFileOpener())
    {
    }

    public OpenSessionLogCommand(ILogFileLocator logFileLocator, IFileOpener fileOpener)
    {
        this.logFileLocator = logFileLocator ?? throw new ArgumentNullException(nameof(logFileLocator));
        this.fileOpener = fileOpener ?? throw new ArgumentNullException(nameof(fileOpener));
    }

    public string Name => "Open-SessionLog";
    public string Description => "Opens the latest CLI session log file from ./logs.";
    public string Usage => "Usage: Open-SessionLog";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count > 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var latestLogPath = logFileLocator.GetLatestLogFilePath();
        if (string.IsNullOrWhiteSpace(latestLogPath))
        {
            await context.Output.WriteLineAsync($"No session log found in '{logFileLocator.GetLogsDirectoryPath()}'.");
            return 1;
        }

        try
        {
            fileOpener.Open(latestLogPath);
            await context.Output.WriteLineAsync($"Opened session log: {latestLogPath}");
            return 0;
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to open session log automatically: {exception.Message}");
            await context.Output.WriteLineAsync($"Log file path: {latestLogPath}");
            return 1;
        }
    }
}
