internal sealed class CommandHistory
{
	private readonly List<string> _commands = [];
	private int _navigationIndex;

	public int Count => _commands.Count;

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

	public bool TryReverseSearch(string query, int startIndex, out string command, out int matchIndex)
	{
		command = string.Empty;
		matchIndex = -1;

		if (_commands.Count == 0)
		{
			return false;
		}

		var index = Math.Min(startIndex, _commands.Count - 1);
		if (index < 0)
		{
			return false;
		}

		for (var current = index; current >= 0; current--)
		{
			if (_commands[current].Contains(query, StringComparison.OrdinalIgnoreCase))
			{
				command = _commands[current];
				matchIndex = current;
				return true;
			}
		}

		return false;
	}
}
