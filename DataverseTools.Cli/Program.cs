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

		var cancellationTokenSource = new CancellationTokenSource();
		Console.CancelKeyPress += (_, eventArgs) =>
		{
			eventArgs.Cancel = true;
			cancellationTokenSource.Cancel();
		};

		var configPath = Path.Combine(Environment.CurrentDirectory, "dataverse.tools.json");
		var configurationStore = new JsonConfigurationStore(configPath);
		var configuration = await configurationStore.LoadAsync(cancellationTokenSource.Token);

		var session = new EnvironmentSession();
		if (!string.IsNullOrWhiteSpace(configuration.ActiveEnvironmentName)
			&& configuration.Environments.Any(environment =>
				environment.Name.Equals(configuration.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase)))
		{
			session.UseEnvironment(configuration.ActiveEnvironmentName);
		}

		var connectionFactory = new DataverseConnectionFactory();
		var earlyBoundInspector = new EarlyBoundInspector();

		var runtime = new CommandRuntime(
			session,
			configuration,
			configurationStore,
			connectionFactory,
			earlyBoundInspector,
			output);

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
			var exitCode = await runtime.ExecuteAsync(commandText, cancellationTokenSource.Token);
			LogCommand(logWriter, $"Command exit code: {exitCode}");
			Environment.Exit(exitCode);
		}

		Console.WriteLine("DataverseTools CLI - PowerShell-style commands (type 'Get-Command' to list, 'Exit' to quit)");
		Console.WriteLine($"Logging command output to: {logFilePath}");
		while (!cancellationTokenSource.IsCancellationRequested)
		{
			var environmentLabel = session.ActiveEnvironmentName ?? "no-env";
			Console.Write($"Dvt[{environmentLabel}]> ");
			var commandLine = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(commandLine))
			{
				continue;
			}

			if (commandLine.Equals("exit", StringComparison.OrdinalIgnoreCase))
			{
				LogCommand(logWriter, "Exit");
				break;
			}

			LogCommand(logWriter, commandLine);
			var exitCode = await runtime.ExecuteAsync(commandLine, cancellationTokenSource.Token);
			LogCommand(logWriter, $"Command exit code: {exitCode}");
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
