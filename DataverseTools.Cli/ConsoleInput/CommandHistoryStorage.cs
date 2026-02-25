internal static class CommandHistoryStorage
{
	public static CommandHistory Load(string historyFilePath, TextWriter output)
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

	public static void Append(string historyFilePath, string command, TextWriter output)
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
