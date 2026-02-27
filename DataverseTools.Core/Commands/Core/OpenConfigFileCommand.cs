using DataverseTools.Core.Runtime;
using System.Diagnostics;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenConfigFileCommand : IToolCommand
{
    private readonly IConfigFileLocator configFileLocator;
    private readonly IFileOpener fileOpener;

    public interface IConfigFileLocator
    {
        string GetConfigFilePath();
    }

    public interface IFileOpener
    {
        void Open(string path);
    }

    private sealed class DefaultConfigFileLocator : IConfigFileLocator
    {
        public string GetConfigFilePath()
        {
            return Path.Combine(System.Environment.CurrentDirectory, "dataverse.tools.json");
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

    public OpenConfigFileCommand()
        : this(new DefaultConfigFileLocator(), new ShellFileOpener())
    {
    }

    public OpenConfigFileCommand(IConfigFileLocator configFileLocator, IFileOpener fileOpener)
    {
        this.configFileLocator = configFileLocator ?? throw new ArgumentNullException(nameof(configFileLocator));
        this.fileOpener = fileOpener ?? throw new ArgumentNullException(nameof(fileOpener));
    }

    public string Name => "Open-ConfigFile";
    public string Description => "Opens dataverse.tools.json from the current working directory.";
    public string Usage => "Usage: Open-ConfigFile";
    public bool RequiresActiveEnvironment => false;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count > 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var configFilePath = configFileLocator.GetConfigFilePath();
        if (!File.Exists(configFilePath))
        {
            await context.Output.WriteLineAsync($"Configuration file was not found: {configFilePath}");
            return 1;
        }

        try
        {
            fileOpener.Open(configFilePath);
            await context.Output.WriteLineAsync($"Opened configuration file: {configFilePath}");
            return 0;
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to open configuration file automatically: {exception.Message}");
            await context.Output.WriteLineAsync($"Configuration file path: {configFilePath}");
            return 1;
        }
    }
}
