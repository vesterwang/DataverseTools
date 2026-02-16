namespace DataverseTools.Core.Runtime;

internal static class FuzzyCommandMatcher
{
    public static IReadOnlyList<string> FindMatches(string input, IEnumerable<string> commands, int maxResults = 5)
    {
        var normalizedInput = Normalize(input);
        if (string.IsNullOrWhiteSpace(normalizedInput))
        {
            return [];
        }

        var candidates = commands
            .Select(command =>
            {
                var normalizedCommand = Normalize(command);
                var distance = Levenshtein(normalizedInput, normalizedCommand);
                var contains = normalizedCommand.Contains(normalizedInput, StringComparison.OrdinalIgnoreCase);
                var startsWith = normalizedCommand.StartsWith(normalizedInput, StringComparison.OrdinalIgnoreCase);
                return new MatchCandidate(command, distance, contains, startsWith);
            })
            .Where(candidate => IsMatchCandidate(normalizedInput, candidate))
            .OrderBy(candidate => candidate.Distance)
            .ThenByDescending(candidate => candidate.StartsWith)
            .ThenByDescending(candidate => candidate.Contains)
            .ThenBy(candidate => candidate.Command.Length)
            .ThenBy(candidate => candidate.Command, StringComparer.OrdinalIgnoreCase)
            .Take(maxResults)
            .Select(candidate => candidate.Command)
            .ToArray();

        return candidates;
    }

    private static bool IsMatchCandidate(string normalizedInput, MatchCandidate candidate)
    {
        var maxDistance = normalizedInput.Length switch
        {
            <= 4 => 1,
            <= 7 => 2,
            _ => 3
        };

        return candidate.StartsWith || candidate.Contains || candidate.Distance <= maxDistance;
    }

    private static string Normalize(string value)
    {
        return new string(value
            .Where(char.IsLetterOrDigit)
            .Select(char.ToLowerInvariant)
            .ToArray());
    }

    private static int Levenshtein(string left, string right)
    {
        if (left.Length == 0)
        {
            return right.Length;
        }

        if (right.Length == 0)
        {
            return left.Length;
        }

        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];

        for (var j = 0; j <= right.Length; j++)
        {
            previous[j] = j;
        }

        for (var i = 1; i <= left.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= right.Length; j++)
            {
                var cost = left[i - 1] == right[j - 1] ? 0 : 1;
                current[j] = Math.Min(
                    Math.Min(current[j - 1] + 1, previous[j] + 1),
                    previous[j - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    private sealed record MatchCandidate(string Command, int Distance, bool Contains, bool StartsWith);
}
