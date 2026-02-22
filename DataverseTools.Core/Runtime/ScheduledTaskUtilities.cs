using DataverseTools.Core.Configuration;

namespace DataverseTools.Core.Runtime;

internal static class ScheduledTaskUtilities
{
    public static string? GetCommandName(string commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        var tokens = Tokenize(commandLine);
        return tokens.Count == 0 ? null : tokens[0];
    }

    public static ScheduledTaskDefinition? FindTaskById(CommandContext context, string taskId)
    {
        lock (context.ScheduledTaskSyncRoot)
        {
            return context.Configuration.ScheduledTasks
                .FirstOrDefault(task => task.Id.Equals(taskId, StringComparison.OrdinalIgnoreCase));
        }
    }

    public static bool IsKnownStatus(string status)
    {
        return ScheduledTaskStatus.All.Any(known => known.Equals(status, StringComparison.OrdinalIgnoreCase));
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
}