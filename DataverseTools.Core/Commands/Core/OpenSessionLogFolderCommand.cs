using DataverseTools.Core.Runtime;
using System.Diagnostics;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenSessionLogFolderCommand : IToolCommand
{
    private readonly ILogFolderLocator logFolderLocator;
    private readonly IFileOpener fileOpener;

    public interface ILogFolderLocator
    {
        string GetLogsDirectoryPath();
    }

    public interface IFileOpener
    {
        void Open(string path);
    }

    private sealed class DefaultLogFolderLocator : ILogFolderLocator
    {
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

    public OpenSessionLogFolderCommand()
        : this(new DefaultLogFolderLocator(), new ShellFileOpener())
    {
    }

    public OpenSessionLogFolderCommand(ILogFolderLocator logFolderLocator, IFileOpener fileOpener)
    {
        this.logFolderLocator = logFolderLocator ?? throw new ArgumentNullException(nameof(logFolderLocator));
        this.fileOpener = fileOpener ?? throw new ArgumentNullException(nameof(fileOpener));
    }

    public string Name => "Open-SessionLogFolder";
    public string Description => "Opens the CLI session logs folder at ./logs.";
    public string Usage => "Usage: Open-SessionLogFolder";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count > 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var logsDirectoryPath = logFolderLocator.GetLogsDirectoryPath();
        if (!Directory.Exists(logsDirectoryPath))
        {
            await context.Output.WriteLineAsync($"Session logs folder was not found: {logsDirectoryPath}");
            return 1;
        }

        try
        {
            fileOpener.Open(logsDirectoryPath);
            await context.Output.WriteLineAsync($"Opened session logs folder: {logsDirectoryPath}");
            return 0;
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to open session logs folder automatically: {exception.Message}");
            await context.Output.WriteLineAsync($"Logs folder path: {logsDirectoryPath}");
            return 1;
        }
    }
}
