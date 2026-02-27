using DataverseTools.Core.Runtime;
using System.Text;

internal sealed class CommandLineEditor
{
	private static readonly PromptHighlight NoPromptHighlight = new(-1, 0, Console.ForegroundColor);
	private readonly CommandRuntime _runtime;
	private readonly CommandHistory _commandHistory;
	private readonly CompletionState _completionState = new();

	public CommandLineEditor(CommandRuntime runtime, CommandHistory commandHistory)
	{
		_runtime = runtime;
		_commandHistory = commandHistory;
	}

	public string ReadLine(string prompt)
	{
		return ReadLine(prompt, NoPromptHighlight);
	}

	public string ReadLine(string prompt, int highlightStart, int highlightLength, ConsoleColor highlightColor)
	{
		return ReadLine(prompt, new PromptHighlight(highlightStart, highlightLength, highlightColor));
	}

	private string ReadLine(string prompt, PromptHighlight promptHighlight)
	{
		var startLeft = Console.CursorLeft;
		var startTop = Console.CursorTop;
		WritePrompt(prompt, promptHighlight);
		var renderState = new LineRenderState(
			startLeft,
			startTop,
			CalculateRenderedLineCount(prompt, startLeft, GetConsoleWidth()));
		var originalTreatControlCAsInput = Console.TreatControlCAsInput;
		Console.TreatControlCAsInput = true;

		try
		{
			var input = new StringBuilder();
			var cursorIndex = 0;
			_completionState.Reset();

			while (true)
			{
				var key = Console.ReadKey(intercept: true);

				if (key.Key == ConsoleKey.Enter)
				{
					Console.WriteLine();
					return input.ToString();
				}

				if (key.Key == ConsoleKey.C && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					Console.WriteLine();
					return string.Empty;
				}

				if (key.Key == ConsoleKey.R && key.Modifiers.HasFlag(ConsoleModifiers.Control))
				{
					HandleReverseSearch(prompt, input, ref cursorIndex, ref renderState, promptHighlight);
					continue;
				}

			if (key.Key == ConsoleKey.Backspace)
			{
				if (cursorIndex > 0)
				{
					var canBackspaceInPlace = CanBackspaceInPlace(cursorIndex, input.Length);
					var removedInputIndex = cursorIndex - 1;
					input.Remove(cursorIndex - 1, 1);
					cursorIndex--;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					var currentInput = input.ToString();
					if (canBackspaceInPlace)
					{
						BackspaceCharacterInPlace(prompt, currentInput, removedInputIndex, cursorIndex, ref renderState);
					}
					else
					{
						RewriteLine(prompt, currentInput, cursorIndex, ref renderState, promptHighlight);
					}
				}

				continue;
			}

			if (key.Key == ConsoleKey.Delete)
			{
				if (cursorIndex < input.Length)
				{
					input.Remove(cursorIndex, 1);
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				}

				continue;
			}

			if (key.Key == ConsoleKey.Tab)
			{
				if (ApplyTabCompletion(input))
				{
					_commandHistory.ResetNavigation();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				}

				continue;
			}

			if (key.Key == ConsoleKey.UpArrow)
			{
				if (_commandHistory.TryGetPrevious(out var previousCommand))
				{
					input.Clear();
					input.Append(previousCommand);
					_completionState.Reset();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				}

				continue;
			}

			if (key.Key == ConsoleKey.DownArrow)
			{
				if (_commandHistory.TryGetNext(out var nextCommand))
				{
					input.Clear();
					input.Append(nextCommand);
					_completionState.Reset();
					cursorIndex = input.Length;
					RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				}

				continue;
			}

			if (key.Key == ConsoleKey.LeftArrow)
			{
				if (cursorIndex > 0)
				{
					cursorIndex--;
					SetCursorPosition(prompt, cursorIndex, renderState);
				}

				continue;
			}

			if (key.Key == ConsoleKey.RightArrow)
			{
				if (cursorIndex < input.Length)
				{
					cursorIndex++;
					SetCursorPosition(prompt, cursorIndex, renderState);
				}

				continue;
			}

			if (key.Key == ConsoleKey.Home)
			{
				cursorIndex = 0;
				SetCursorPosition(prompt, cursorIndex, renderState);
				continue;
			}

			if (key.Key == ConsoleKey.End)
			{
				cursorIndex = input.Length;
				SetCursorPosition(prompt, cursorIndex, renderState);
				continue;
			}

				if (!char.IsControl(key.KeyChar))
				{
					var canWriteInPlace = CanWriteCharacterInPlace(cursorIndex, input.Length);
					input.Insert(cursorIndex, key.KeyChar);
					cursorIndex++;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					var currentInput = input.ToString();
					if (canWriteInPlace)
					{
						WriteCharacterInPlace(key.KeyChar, prompt, currentInput, ref renderState);
					}
					else
					{
						RewriteLine(prompt, currentInput, cursorIndex, ref renderState, promptHighlight);
					}
				}
			}
		}
		finally
		{
			Console.TreatControlCAsInput = originalTreatControlCAsInput;
		}
	}

	private bool ApplyTabCompletion(StringBuilder input)
	{
		var text = input.ToString();
		var tokens = Tokenize(text);
		var endsWithSpace = text.Length == 0 || char.IsWhiteSpace(text[^1]);

		if (tokens.Count == 0)
		{
			var matches = CommandCompletion.GetCommandMatches(_runtime.RegisteredCommands, string.Empty);
			return ApplyCompletion(matches, string.Empty, CompletionMode.Command, null, input);
		}

		if (tokens.Count == 1 && !endsWithSpace)
		{
			var prefix = ResolveCompletionPrefix(tokens[0], CompletionMode.Command, null);
			var matches = CommandCompletion.GetCommandMatches(_runtime.RegisteredCommands, prefix);
			return ApplyCompletion(matches, prefix, CompletionMode.Command, null, input);
		}

		var commandName = tokens[0];
		var command = ResolveCommandForTabCompletion(_runtime.RegisteredCommands, commandName);

		if (command is null)
		{
			return false;
		}

		if (TryResolveArgumentValueCompletion(tokens, endsWithSpace, out var argumentKey, out var valuePrefix))
		{
			valuePrefix = ResolveCompletionPrefix(valuePrefix, CompletionMode.ArgumentValue, command.Name);
			var assignedArguments = GetAssignedArguments(tokens);
			var valueMatches = _runtime.GetArgumentValueMatches(command, argumentKey, assignedArguments, valuePrefix);
			return ApplyCompletion(valueMatches, valuePrefix, CompletionMode.ArgumentValue, command.Name, input);
		}

		var argumentPrefix = string.Empty;
		if (!endsWithSpace)
		{
			argumentPrefix = tokens[^1];
		}
		argumentPrefix = ResolveCompletionPrefix(argumentPrefix, CompletionMode.Argument, command.Name);

		var normalizedPrefix = argumentPrefix.StartsWith('-') ? argumentPrefix[1..] : argumentPrefix;
		var assignedKeys = GetAssignedArgumentKeys(tokens);
		var argumentMatches = CommandCompletion.GetArgumentMatches(command, normalizedPrefix, assignedKeys)
			.Select(match => $"-{match}")
			.ToArray();

		return ApplyCompletion(argumentMatches, argumentPrefix, CompletionMode.Argument, command.Name, input);
	}

	internal static bool TryResolveArgumentValueCompletion(
		IReadOnlyList<string> tokens,
		bool endsWithSpace,
		out string argumentKey,
		out string valuePrefix)
	{
		argumentKey = string.Empty;
		valuePrefix = string.Empty;

		if (tokens.Count < 2)
		{
			return false;
		}

		if (endsWithSpace)
		{
			var lastToken = tokens[^1];
			if (!lastToken.StartsWith('-'))
			{
				return false;
			}

			argumentKey = lastToken.TrimStart('-');
			return !string.IsNullOrWhiteSpace(argumentKey);
		}

		var currentToken = tokens[^1];
		if (currentToken.StartsWith('-') || tokens.Count < 3)
		{
			return false;
		}

		var previousToken = tokens[^2];
		if (!previousToken.StartsWith('-'))
		{
			return false;
		}

		argumentKey = previousToken.TrimStart('-');
		if (string.IsNullOrWhiteSpace(argumentKey))
		{
			return false;
		}

		valuePrefix = currentToken;
		return true;
	}

	internal static IToolCommand? ResolveCommandForTabCompletion(IEnumerable<IToolCommand> commands, string commandName)
	{
		return commands.FirstOrDefault(candidate =>
			candidate.Name.Equals(commandName, StringComparison.OrdinalIgnoreCase)
			|| candidate.Aliases.Any(alias => alias.Equals(commandName, StringComparison.OrdinalIgnoreCase)));
	}

	internal string ResolveCompletionPrefix(string currentPrefix, CompletionMode mode, string? commandName)
	{
		return ResolveCompletionPrefix(
			currentPrefix,
			mode,
			commandName,
			_completionState.Mode,
			_completionState.Prefix,
			_completionState.CommandName,
			_completionState.Matches);
	}

	internal static string ResolveCompletionPrefix(
		string currentPrefix,
		CompletionMode mode,
		string? commandName,
		CompletionMode stateMode,
		string statePrefix,
		string? stateCommandName,
		IReadOnlyList<string> stateMatches)
	{
		if (stateMode != mode)
		{
			return currentPrefix;
		}

		if (!string.Equals(commandName, stateCommandName, StringComparison.OrdinalIgnoreCase))
		{
			return currentPrefix;
		}

		if (stateMatches.Count <= 1)
		{
			return currentPrefix;
		}

		if (stateMatches.Any(match => match.Equals(currentPrefix, StringComparison.OrdinalIgnoreCase)))
		{
			return statePrefix;
		}

		return currentPrefix;
	}

	private bool ApplyCompletion(
		IReadOnlyList<string> matches,
		string prefix,
		CompletionMode mode,
		string? commandName,
		StringBuilder input)
	{
		if (matches.Count == 0)
		{
			return false;
		}

		if (!_completionState.Matches.SequenceEqual(matches, StringComparer.OrdinalIgnoreCase)
			|| !string.Equals(_completionState.Prefix, prefix, StringComparison.OrdinalIgnoreCase)
			|| _completionState.Mode != mode
			|| !string.Equals(_completionState.CommandName, commandName, StringComparison.OrdinalIgnoreCase))
		{
			_completionState.Set(mode, prefix, commandName, matches);
		}
		else
		{
			_completionState.Advance();
		}

		var suggestion = _completionState.CurrentSuggestion;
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

	private static Dictionary<string, string> GetAssignedArguments(IReadOnlyList<string> tokens)
	{
		var assigned = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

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

			var value = "true";
			if (index + 1 < tokens.Count && !tokens[index + 1].StartsWith('-'))
			{
				value = tokens[index + 1];
				index++;
			}

			assigned[key] = value;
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

	private static void RewriteLine(
		string prompt,
		string input,
		int cursorIndex,
		ref LineRenderState renderState,
		PromptHighlight promptHighlight)
	{
		var width = GetConsoleWidth();
		for (var lineOffset = 0; lineOffset < renderState.RenderedLineCount; lineOffset++)
		{
			var left = lineOffset == 0 ? renderState.StartLeft : 0;
			var top = renderState.StartTop + lineOffset;
			SetCursorPositionSafe(left, top);
			Console.Write(new string(' ', Math.Max(width - left, 0)));
		}

		SetCursorPositionSafe(renderState.StartLeft, renderState.StartTop);
		WritePrompt(prompt, promptHighlight);
		Console.Write(input);

		var content = prompt + input;
		renderState = renderState with
		{
			RenderedLineCount = CalculateRenderedLineCount(content, renderState.StartLeft, width)
		};

		var position = CalculateCursorPosition(
			renderState.StartLeft,
			renderState.StartTop,
			prompt.Length + cursorIndex,
			width);
		SetCursorPositionSafe(position.Left, position.Top);
	}

	private static void RewriteAbsoluteLine(string content, int cursorColumn, ref LineRenderState renderState)
	{
		var width = GetConsoleWidth();
		for (var lineOffset = 0; lineOffset < renderState.RenderedLineCount; lineOffset++)
		{
			var left = lineOffset == 0 ? renderState.StartLeft : 0;
			var top = renderState.StartTop + lineOffset;
			SetCursorPositionSafe(left, top);
			Console.Write(new string(' ', Math.Max(width - left, 0)));
		}

		SetCursorPositionSafe(renderState.StartLeft, renderState.StartTop);
		Console.Write(content);

		renderState = renderState with
		{
			RenderedLineCount = CalculateRenderedLineCount(content, renderState.StartLeft, width)
		};

		var position = CalculateCursorPosition(renderState.StartLeft, renderState.StartTop, cursorColumn, width);
		SetCursorPositionSafe(position.Left, position.Top);
	}

	private static void SetCursorPosition(string prompt, int cursorIndex, LineRenderState renderState)
	{
		var width = GetConsoleWidth();
		var position = CalculateCursorPosition(
			renderState.StartLeft,
			renderState.StartTop,
			prompt.Length + cursorIndex,
			width);

		SetCursorPositionSafe(position.Left, position.Top);
	}

	private void HandleReverseSearch(
		string prompt,
		StringBuilder input,
		ref int cursorIndex,
		ref LineRenderState renderState,
		PromptHighlight promptHighlight)
	{
		var originalInput = input.ToString();
		var originalCursor = cursorIndex;
		var searchQuery = new StringBuilder();
		var searchIndex = _commandHistory.Count - 1;
		string? match = null;
		var matchIndex = -1;

		void RefreshMatch()
		{
			if (_commandHistory.TryReverseSearch(searchQuery.ToString(), searchIndex, out var found, out var foundIndex))
			{
				match = found;
				matchIndex = foundIndex;
				return;
			}

			match = null;
			matchIndex = -1;
		}

		RefreshMatch();

		while (true)
		{
			RewriteSearchLine(searchQuery.ToString(), match ?? string.Empty, ref renderState);
			var key = Console.ReadKey(intercept: true);

			if (key.Key == ConsoleKey.Enter)
			{
				if (!string.IsNullOrEmpty(match))
				{
					input.Clear();
					input.Append(match);
					cursorIndex = input.Length;
					_commandHistory.ResetNavigation();
					_completionState.Reset();
					RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
					return;
				}

				input.Clear();
				input.Append(originalInput);
				cursorIndex = originalCursor;
				RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				return;
			}

			if (key.Key == ConsoleKey.Escape)
			{
				input.Clear();
				input.Append(originalInput);
				cursorIndex = originalCursor;
				RewriteLine(prompt, input.ToString(), cursorIndex, ref renderState, promptHighlight);
				return;
			}

			if (key.Key == ConsoleKey.Backspace)
			{
				if (searchQuery.Length > 0)
				{
					searchQuery.Remove(searchQuery.Length - 1, 1);
					searchIndex = _commandHistory.Count - 1;
					RefreshMatch();
				}

				continue;
			}

			if (key.Key == ConsoleKey.R && key.Modifiers.HasFlag(ConsoleModifiers.Control))
			{
				searchIndex = matchIndex > 0 ? matchIndex - 1 : -1;
				RefreshMatch();
				continue;
			}

			if (!char.IsControl(key.KeyChar))
			{
				searchQuery.Append(key.KeyChar);
				searchIndex = _commandHistory.Count - 1;
				RefreshMatch();
			}
		}
	}

	private static void RewriteSearchLine(string query, string match, ref LineRenderState renderState)
	{
		var searchLine = $"(reverse-i-search)`{query}': {match}";
		RewriteAbsoluteLine(searchLine, searchLine.Length, ref renderState);
	}

	internal static bool CanWriteCharacterInPlace(int cursorIndex, int inputLength)
	{
		return cursorIndex >= 0
			&& inputLength >= 0
			&& cursorIndex == inputLength;
	}

	internal static bool CanBackspaceInPlace(int cursorIndex, int inputLength)
	{
		return cursorIndex > 0
			&& inputLength > 0
			&& cursorIndex == inputLength;
	}

	private static void WriteCharacterInPlace(char character, string prompt, string input, ref LineRenderState renderState)
	{
		Console.Write(character);
		var width = GetConsoleWidth();
		var content = prompt + input;
		renderState = renderState with
		{
			RenderedLineCount = CalculateRenderedLineCount(content, renderState.StartLeft, width)
		};
	}

	private static void BackspaceCharacterInPlace(
		string prompt,
		string input,
		int removedInputIndex,
		int cursorIndex,
		ref LineRenderState renderState)
	{
		var width = GetConsoleWidth();
		var removedPosition = CalculateCursorPosition(
			renderState.StartLeft,
			renderState.StartTop,
			prompt.Length + removedInputIndex,
			width);
		SetCursorPositionSafe(removedPosition.Left, removedPosition.Top);
		Console.Write(' ');

		var newCursorPosition = CalculateCursorPosition(
			renderState.StartLeft,
			renderState.StartTop,
			prompt.Length + cursorIndex,
			width);
		SetCursorPositionSafe(newCursorPosition.Left, newCursorPosition.Top);

		var content = prompt + input;
		renderState = renderState with
		{
			RenderedLineCount = CalculateRenderedLineCount(content, renderState.StartLeft, width)
		};
	}

	private static void WritePrompt(string prompt, PromptHighlight promptHighlight)
	{
		if (promptHighlight.Start < 0
			|| promptHighlight.Length <= 0
			|| promptHighlight.Start >= prompt.Length)
		{
			Console.Write(prompt);
			return;
		}

		var highlightLength = Math.Min(promptHighlight.Length, prompt.Length - promptHighlight.Start);
		if (highlightLength <= 0)
		{
			Console.Write(prompt);
			return;
		}

		var originalColor = Console.ForegroundColor;
		try
		{
			Console.Write(prompt[..promptHighlight.Start]);
			Console.ForegroundColor = promptHighlight.Color;
			Console.Write(prompt.Substring(promptHighlight.Start, highlightLength));
			Console.ForegroundColor = originalColor;
			Console.Write(prompt[(promptHighlight.Start + highlightLength)..]);
		}
		finally
		{
			Console.ForegroundColor = originalColor;
		}
	}

	internal static int CalculateRenderedLineCount(string text, int startLeft, int bufferWidth)
	{
		if (bufferWidth <= 0)
		{
			return 1;
		}

		return (Math.Max(startLeft, 0) + text.Length) / bufferWidth + 1;
	}

	internal static (int Left, int Top) CalculateCursorPosition(int startLeft, int startTop, int contentLength, int bufferWidth)
	{
		var width = Math.Max(bufferWidth, 1);
		var absoluteColumn = Math.Max(startLeft, 0) + Math.Max(contentLength, 0);
		var top = Math.Max(startTop, 0) + absoluteColumn / width;
		var left = absoluteColumn % width;
		return (left, top);
	}

	private static int GetConsoleWidth()
	{
		return Math.Max(Console.BufferWidth, 1);
	}

	private static int GetConsoleHeight()
	{
		return Math.Max(Console.BufferHeight, 1);
	}

	private static void SetCursorPositionSafe(int left, int top)
	{
		var width = GetConsoleWidth();
		var safeLeft = Math.Clamp(left, 0, width - 1);
		var safeTop = Math.Max(top, 0);

		EnsureBufferHeightForTop(safeTop);

		var height = GetConsoleHeight();
		if (safeTop >= height)
		{
			safeTop = height - 1;
		}

		Console.SetCursorPosition(safeLeft, safeTop);
	}

	private static void EnsureBufferHeightForTop(int top)
	{
		if (top < GetConsoleHeight())
		{
			return;
		}

		if (!OperatingSystem.IsWindows())
		{
			return;
		}

		try
		{
			Console.BufferHeight = top + 1;
		}
		catch (ArgumentOutOfRangeException)
		{
		}
		catch (IOException)
		{
		}
	}

	private readonly record struct LineRenderState(int StartLeft, int StartTop, int RenderedLineCount);
	private readonly record struct PromptHighlight(int Start, int Length, ConsoleColor Color);
}
