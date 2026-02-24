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

		await using var runtime = new CommandRuntime(
			session,
			configuration,
			configurationStore,
			connectionFactory,
			earlyBoundInspector,
			output,
			enableScheduledTaskWorker: true,
			applicationCancellationToken: cancellationTokenSource.Token);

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

		Console.WriteLine();
		Console.WriteLine("╔════════════════════════════════════════════════════════════╗");
		Console.WriteLine("║         Welcome to DataverseTools CLI                      ║");
		Console.WriteLine("╚════════════════════════════════════════════════════════════╝");
		Console.WriteLine();
		Console.WriteLine("Quick Tips:");
		Console.WriteLine("  • Type 'Get-Command' to list all available commands");
		Console.WriteLine("  • Press 'Tab' to autocomplete commands and arguments");
		Console.WriteLine("  • Type 'Exit' to quit");
		Console.WriteLine();
		Console.WriteLine($"Logging command output to: {logFilePath}");

		var historyFilePath = Path.Combine(logsPath, ".history");
		var commandHistory = LoadCommandHistory(historyFilePath, output);

		while (!cancellationTokenSource.IsCancellationRequested)
		{
			var environmentLabel = session.ActiveEnvironmentName ?? "no-env";
			var prompt = $"Dvt[{environmentLabel}]> ";
			var commandLine = ReadCommandLine(prompt, runtime, commandHistory);
			if (string.IsNullOrWhiteSpace(commandLine))
			{
				continue;
			}

			if (commandHistory.Add(commandLine))
			{
				AppendCommandHistory(historyFilePath, commandLine, output);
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

	private static string ReadCommandLine(string prompt, CommandRuntime runtime, CommandHistory commandHistory)
	{
		Console.Write(prompt);

		var input = new StringBuilder();
		var completionState = new CompletionState();

		while (true)
		{
			var key = Console.ReadKey(intercept: true);

			if (key.Key == ConsoleKey.Enter)
			{
				Console.WriteLine();
				return input.ToString();
			}

			if (key.Key == ConsoleKey.Backspace)
			{
				if (input.Length > 0)
				{
					input.Remove(input.Length - 1, 1);
					commandHistory.ResetNavigation();
					completionState.Reset();
					RewriteLine(prompt, input.ToString());
				}

				continue;
			}

			if (key.Key == ConsoleKey.Tab)
			{
				if (ApplyTabCompletion(prompt, input, runtime, completionState))
				{
					commandHistory.ResetNavigation();
					RewriteLine(prompt, input.ToString());
				}

				continue;
			}

			if (key.Key == ConsoleKey.UpArrow)
			{
				if (commandHistory.TryGetPrevious(out var previousCommand))
				{
					input.Clear();
					input.Append(previousCommand);
					completionState.Reset();
					RewriteLine(prompt, input.ToString());
				}

				continue;
			}

			if (key.Key == ConsoleKey.DownArrow)
			{
				if (commandHistory.TryGetNext(out var nextCommand))
				{
					input.Clear();
					input.Append(nextCommand);
					completionState.Reset();
					RewriteLine(prompt, input.ToString());
				}

				continue;
			}

			if (!char.IsControl(key.KeyChar))
			{
				input.Append(key.KeyChar);
				commandHistory.ResetNavigation();
				completionState.Reset();
				Console.Write(key.KeyChar);
			}
		}
	}

	private static bool ApplyTabCompletion(string prompt, StringBuilder input, CommandRuntime runtime, CompletionState completionState)
	{
		var text = input.ToString();
		var tokens = Tokenize(text);
		var endsWithSpace = text.Length == 0 || char.IsWhiteSpace(text[^1]);

		if (tokens.Count == 0)
		{
			var matches = CommandCompletion.GetCommandMatches(runtime.RegisteredCommands, string.Empty);
			return ApplyCompletion(matches, string.Empty, completionState, CompletionMode.Command, null, input);
		}

		if (tokens.Count == 1 && !endsWithSpace)
		{
			var prefix = tokens[0];
			var matches = CommandCompletion.GetCommandMatches(runtime.RegisteredCommands, prefix);
			return ApplyCompletion(matches, prefix, completionState, CompletionMode.Command, null, input);
		}

		var commandName = tokens[0];
		var command = runtime.RegisteredCommands.FirstOrDefault(candidate =>
			candidate.Name.Equals(commandName, StringComparison.OrdinalIgnoreCase));

		if (command is null)
		{
			return false;
		}

		var argumentPrefix = string.Empty;
		if (!endsWithSpace)
		{
			argumentPrefix = tokens[^1];
		}

		var normalizedPrefix = argumentPrefix.StartsWith('-') ? argumentPrefix[1..] : argumentPrefix;
		var assignedKeys = GetAssignedArgumentKeys(tokens);
		var argumentMatches = CommandCompletion.GetArgumentMatches(command, normalizedPrefix, assignedKeys)
			.Select(match => $"-{match}")
			.ToArray();

		return ApplyCompletion(argumentMatches, argumentPrefix, completionState, CompletionMode.Argument, commandName, input);
	}

	private static bool ApplyCompletion(
		IReadOnlyList<string> matches,
		string prefix,
		CompletionState completionState,
		CompletionMode mode,
		string? commandName,
		StringBuilder input)
	{
		if (matches.Count == 0)
		{
			return false;
		}

		if (!completionState.Matches.SequenceEqual(matches, StringComparer.OrdinalIgnoreCase)
			|| !string.Equals(completionState.Prefix, prefix, StringComparison.OrdinalIgnoreCase)
			|| completionState.Mode != mode
			|| !string.Equals(completionState.CommandName, commandName, StringComparison.OrdinalIgnoreCase))
		{
			completionState.Set(mode, prefix, commandName, matches);
		}
		else
		{
			completionState.Advance();
		}

		var suggestion = completionState.CurrentSuggestion;
		if (string.IsNullOrWhiteSpace(suggestion))
		{
			return false;
		}

		ReplaceLastToken(input, suggestion);
		return true;
	}

	private static void ReplaceLastToken(StringBuilder input, string replacement)
	{
		if (input.Length == 0)
		{
			input.Append(replacement);
			return;
		}

		if (char.IsWhiteSpace(input[^1]))
		{
			input.Append(replacement);
			return;
		}

		var lastSpaceIndex = -1;
		for (var index = input.Length - 1; index >= 0; index--)
		{
			if (char.IsWhiteSpace(input[index]))
			{
				lastSpaceIndex = index;
				break;
			}
		}

		var startIndex = lastSpaceIndex + 1;
		input.Remove(startIndex, input.Length - startIndex);
		input.Append(replacement);
	}

	private static HashSet<string> GetAssignedArgumentKeys(IReadOnlyList<string> tokens)
	{
		var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

		for (var index = 1; index < tokens.Count; index++)
		{
			var token = tokens[index];
			if (!token.StartsWith('-'))
			{
				continue;
			}

			var key = token.TrimStart('-');
			if (string.IsNullOrWhiteSpace(key))
			{
				continue;
			}

			if (index + 1 < tokens.Count && !tokens[index + 1].StartsWith('-'))
			{
				assigned.Add(key);
				index++;
			}
		}

		return assigned;
	}

	private static List<string> Tokenize(string commandLine)
	{
		var result = new List<string>();
		var current = new List<char>();
		var inQuotes = false;

		foreach (var character in commandLine)
		{
			if (character == '"')
			{
				inQuotes = !inQuotes;
				continue;
			}

			if (char.IsWhiteSpace(character) && !inQuotes)
			{
				if (current.Count > 0)
				{
					result.Add(new string(current.ToArray()));
					current.Clear();
				}

				continue;
			}

			current.Add(character);
		}

		if (current.Count > 0)
		{
			result.Add(new string(current.ToArray()));
		}

		return result;
	}

	private static void RewriteLine(string prompt, string input)
	{
		Console.Write('\r');
		Console.Write(new string(' ', Console.BufferWidth - 1));
		Console.Write('\r');
		Console.Write(prompt);
		Console.Write(input);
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

	private static CommandHistory LoadCommandHistory(string historyFilePath, TextWriter output)
	{
		var history = new CommandHistory();
		try
		{
			if (!File.Exists(historyFilePath))
			{
				return history;
			}

			foreach (var command in File.ReadLines(historyFilePath))
			{
				history.Add(command);
			}
		}
		catch (Exception exception)
		{
			output.WriteLine($"Warning: failed to load command history from '{historyFilePath}': {exception.Message}");
		}

		return history;
	}

	private static void AppendCommandHistory(string historyFilePath, string command, TextWriter output)
	{
		if (string.IsNullOrWhiteSpace(command))
		{
			return;
		}

		try
		{
			var directory = Path.GetDirectoryName(historyFilePath);
			if (!string.IsNullOrWhiteSpace(directory))
			{
				Directory.CreateDirectory(directory);
			}

			File.AppendAllText(historyFilePath, command + Environment.NewLine);
		}
		catch (Exception exception)
		{
			output.WriteLine($"Warning: failed to persist command history to '{historyFilePath}': {exception.Message}");
		}
	}
}

internal enum CompletionMode
{
	None,
	Command,
	Argument
}

internal sealed class CommandHistory
{
	private readonly List<string> _commands = [];
	private int _navigationIndex;

	public bool Add(string command)
	{
		if (string.IsNullOrWhiteSpace(command))
		{
			return false;
		}

		if (_commands.Count == 0 || !_commands[^1].Equals(command, StringComparison.OrdinalIgnoreCase))
		{
			_commands.Add(command);
			_navigationIndex = _commands.Count;
			return true;
		}

		_navigationIndex = _commands.Count;
		return false;
	}

	public bool TryGetPrevious(out string command)
	{
		command = string.Empty;
		if (_commands.Count == 0)
		{
			return false;
		}

		if (_navigationIndex > _commands.Count)
		{
			_navigationIndex = _commands.Count;
		}

		if (_navigationIndex == 0)
		{
			command = _commands[0];
			return true;
		}

		_navigationIndex--;
		command = _commands[_navigationIndex];
		return true;
	}

	public bool TryGetNext(out string command)
	{
		command = string.Empty;
		if (_commands.Count == 0)
		{
			return false;
		}

		if (_navigationIndex >= _commands.Count)
		{
			return false;
		}

		_navigationIndex++;
		if (_navigationIndex == _commands.Count)
		{
			command = string.Empty;
			return true;
		}

		command = _commands[_navigationIndex];
		return true;
	}

	public void ResetNavigation()
	{
		_navigationIndex = _commands.Count;
	}
}

internal sealed class CompletionState
{
	public CompletionMode Mode { get; private set; } = CompletionMode.None;
	public string Prefix { get; private set; } = string.Empty;
	public string? CommandName { get; private set; }
	public int Index { get; private set; }
	public IReadOnlyList<string> Matches { get; private set; } = [];
	public string? CurrentSuggestion => Matches.Count > 0 ? Matches[Index] : null;

	public void Set(CompletionMode mode, string prefix, string? commandName, IReadOnlyList<string> matches)
	{
		Mode = mode;
		Prefix = prefix;
		CommandName = commandName;
		Matches = matches;
		Index = 0;
	}

	public void Advance()
	{
		if (Matches.Count == 0)
		{
			return;
		}

		Index = (Index + 1) % Matches.Count;
	}

	public void Reset()
	{
		Mode = CompletionMode.None;
		Prefix = string.Empty;
		CommandName = null;
		Matches = [];
		Index = 0;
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
