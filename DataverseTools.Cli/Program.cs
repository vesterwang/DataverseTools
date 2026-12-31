using DataverseTools.Core.Commands;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using System.Text;
using DataverseTools.Cli;

public static class Program
{
	[STAThread]
	public static async Task Main(string[] args)
	{
		if (args.Length == 1 && IsHelpFlag(args[0]))
		{
			Console.WriteLine(CliInfo.GetHelpText());
			return;
		}

		if (args.Length == 1 && IsVersionFlag(args[0]))
		{
			Console.WriteLine(CliInfo.GetVersion());
			return;
		}

		var logsPath = Path.Combine(Environment.CurrentDirectory, "logs");
		Directory.CreateDirectory(logsPath);
		var logFilePath = Path.Combine(logsPath, $"dataverse-tools-{DateTime.Now:yyyyMMdd-HHmmss}.log");

		using var fileStream = new FileStream(logFilePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
		using var logWriter = new StreamWriter(fileStream, Encoding.UTF8) { AutoFlush = true };
		using var output = new TeeTextWriter(Console.Out, new TimestampedTextWriter(logWriter));

		var applicationCancellationTokenSource = new CancellationTokenSource();
		CancellationTokenSource? activeCommandCancellationTokenSource = null;
		Console.CancelKeyPress += (_, eventArgs) =>
		{
			eventArgs.Cancel = true;

			if (activeCommandCancellationTokenSource is { IsCancellationRequested: false })
			{
				activeCommandCancellationTokenSource.Cancel();
			}
		};

		var configPath = Path.Combine(Environment.CurrentDirectory, "dataverse.tools.json");
		var configurationStore = new JsonConfigurationStore(configPath);
		var configuration = await configurationStore.LoadAsync(applicationCancellationTokenSource.Token);

		var session = new EnvironmentSession();
		if (!string.IsNullOrWhiteSpace(configuration.ActiveEnvironmentName)
			&& configuration.Environments.Any(environment =>
				environment.Name.Equals(configuration.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase)))
		{
			session.UseEnvironment(configuration.ActiveEnvironmentName);
		}

		var connectionFactory = new DataverseConnectionFactory();
		var earlyBoundInspector = new EarlyBoundInspector();

		await using var runtime = new CommandRuntime(
			session,
			configuration,
			configurationStore,
			connectionFactory,
			earlyBoundInspector,
			output,
			enableScheduledTaskWorker: true,
			applicationCancellationToken: applicationCancellationTokenSource.Token);

		runtime.RegisterModule(new BuiltInModule());

		var pluginPath = Path.Combine(Environment.CurrentDirectory, "plugins");
		Directory.CreateDirectory(pluginPath);
		PluginLoader.LoadModules(pluginPath, output)
			.ToList()
			.ForEach(runtime.RegisterModule);

		LogCommand(logWriter, $"Session started. Log file: {logFilePath}");

		if (args.Length > 0)
		{
			var commandText = string.Join(' ', args);
			LogCommand(logWriter, commandText);
			using var commandCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(applicationCancellationTokenSource.Token);
			activeCommandCancellationTokenSource = commandCancellationTokenSource;
			var exitCode = args.Length == 1
				? await runtime.ExecuteAsync(commandText, commandCancellationTokenSource.Token)
				: await runtime.ExecuteArgumentsAsync(args, commandCancellationTokenSource.Token);
			activeCommandCancellationTokenSource = null;
			LogCommand(logWriter, $"Command exit code: {exitCode}");
			Environment.Exit(exitCode);
		}

		Console.WriteLine();
		var cliVersion = CliInfo.GetVersion();
		const int welcomeInnerWidth = 58;
		var welcomeText = $"Welcome to DataverseTools CLI - {cliVersion}";
		if (welcomeText.Length > welcomeInnerWidth)
		{
			welcomeText = welcomeText[..welcomeInnerWidth];
		}
		var leftPadding = (welcomeInnerWidth - welcomeText.Length) / 2;
		var centeredWelcomeText = welcomeText.PadLeft(welcomeText.Length + leftPadding).PadRight(welcomeInnerWidth);

		Console.WriteLine("╔════════════════════════════════════════════════════════════╗");
		Console.WriteLine($"║ {centeredWelcomeText} ║");
		Console.WriteLine("╚════════════════════════════════════════════════════════════╝");
		Console.WriteLine();
		Console.WriteLine("Quick Tips");
		Console.WriteLine("  List-Command  List all available commands");
		Console.WriteLine("  Tab           Autocomplete commands and arguments");
		Console.WriteLine("  Ctrl+R        Search command history");
		Console.WriteLine("  Ctrl+C        Cancel input or interrupt a running command");
		Console.WriteLine("  Exit          Quit the CLI");
		Console.WriteLine();

		var historyFilePath = Path.Combine(logsPath, ".history");
		var commandHistory = CommandHistoryStorage.Load(historyFilePath, output);
		var commandLineEditor = new CommandLineEditor(runtime, commandHistory);

		while (true)
		{
			Console.ResetColor();
			var environmentLabel = session.ActiveEnvironmentName ?? "no-env";
			var prompt = $"Dvt[{environmentLabel}]> ";
			var commandLine = commandLineEditor.ReadLine(
				prompt,
				highlightStart: "Dvt[".Length,
				highlightLength: environmentLabel.Length,
				highlightColor: GetEnvironmentPromptColor(session));

			if (string.IsNullOrWhiteSpace(commandLine))
			{
				continue;
			}

			if (commandHistory.Add(commandLine))
			{
				CommandHistoryStorage.Append(historyFilePath, commandLine, output);
			}

			if (commandLine.Equals("exit", StringComparison.OrdinalIgnoreCase))
			{
				LogCommand(logWriter, "Exit");
				break;
			}

			LogCommand(logWriter, commandLine);

			using var commandCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(applicationCancellationTokenSource.Token);
			activeCommandCancellationTokenSource = commandCancellationTokenSource;

			try
			{
				var exitCode = await runtime.ExecuteAsync(commandLine, commandCancellationTokenSource.Token);
				LogCommand(logWriter, $"Command exit code: {exitCode}");
			}
			catch (OperationCanceledException) when (commandCancellationTokenSource.IsCancellationRequested)
			{
				await output.WriteLineAsync("Command cancelled.");
				LogCommand(logWriter, "Command cancelled.");
			}
			finally
			{
				activeCommandCancellationTokenSource = null;
			}
		}

		LogCommand(logWriter, "Session ended.");

	}


	private static bool IsHelpFlag(string argument)
	{
		return argument.Equals("--help", StringComparison.OrdinalIgnoreCase)
			|| argument.Equals("-h", StringComparison.OrdinalIgnoreCase)
			|| argument.Equals("/?", StringComparison.OrdinalIgnoreCase);
	}

	private static bool IsVersionFlag(string argument)
	{
		return argument.Equals("--version", StringComparison.OrdinalIgnoreCase)
			|| argument.Equals("-v", StringComparison.OrdinalIgnoreCase);
	}

	internal static ConsoleColor GetEnvironmentPromptColor(EnvironmentSession session)
	{
		return session.HasActiveConnection ? ConsoleColor.Green : ConsoleColor.Red;
	}

	private static void LogCommand(TextWriter writer, string text)
	{
		writer.WriteLine($"[{DateTimeOffset.Now:O}]> {text}");
	}

}

internal sealed class TeeTextWriter : TextWriter
{
	private readonly TextWriter[] _writers;

	public TeeTextWriter(params TextWriter[] writers)
	{
		_writers = writers;
	}

	public override Encoding Encoding => Encoding.UTF8;

	public override void Write(char value)
	{
		foreach (var writer in _writers)
		{
			writer.Write(value);
		}
	}

	public override void Write(string? value)
	{
		foreach (var writer in _writers)
		{
			writer.Write(value);
		}
	}

	public override void WriteLine(string? value)
	{
		foreach (var writer in _writers)
		{
			writer.WriteLine(value);
		}
	}

	public override Task WriteLineAsync(string? value)
	{
		return Task.WhenAll(_writers.Select(writer => writer.WriteLineAsync(value)));
	}

	public override Task WriteAsync(char value)
	{
		return Task.WhenAll(_writers.Select(writer => writer.WriteAsync(value)));
	}

	public override Task WriteAsync(string? value)
	{
		return Task.WhenAll(_writers.Select(writer => writer.WriteAsync(value)));
	}

	protected override void Dispose(bool disposing)
	{
		if (!disposing)
		{
			return;
		}

		foreach (var writer in _writers)
		{
			writer.Flush();
		}

		base.Dispose(disposing);
	}
}

internal sealed class TimestampedTextWriter : TextWriter
{
	private readonly TextWriter _inner;
	private bool _lineStart = true;

	public TimestampedTextWriter(TextWriter inner)
	{
		_inner = inner;
	}

	public override Encoding Encoding => _inner.Encoding;

	public override void Write(char value)
	{
		WritePrefixIfNeeded();
		_inner.Write(value);
		if (value == '\n')
		{
			_lineStart = true;
		}
	}

	public override void Write(string? value)
	{
		if (string.IsNullOrEmpty(value))
		{
			return;
		}

		foreach (var character in value)
		{
			Write(character);
		}
	}

	public override void WriteLine(string? value)
	{
		Write(value);
		Write(Environment.NewLine);
	}

	public override Task WriteAsync(char value)
	{
		Write(value);
		return Task.CompletedTask;
	}

	public override Task WriteAsync(string? value)
	{
		Write(value);
		return Task.CompletedTask;
	}

	public override Task WriteLineAsync(string? value)
	{
		WriteLine(value);
		return Task.CompletedTask;
	}

	private void WritePrefixIfNeeded()
	{
		if (!_lineStart)
		{
			return;
		}

		_inner.Write($"[{DateTimeOffset.Now:O}] ");
		_lineStart = false;
	}
}
