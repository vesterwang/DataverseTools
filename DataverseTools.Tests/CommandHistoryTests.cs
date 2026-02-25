namespace DataverseTools.Tests;

public class CommandHistoryTests
{
    [Fact]
    public void Add_ReturnsFalseForWhitespaceAndConsecutiveDuplicate()
    {
        var history = new CommandHistory();

        Assert.False(history.Add("   "));
        Assert.True(history.Add("Get-Command"));
        Assert.False(history.Add("get-command"));
        Assert.True(history.Add("Get-Help -Name Get-Command"));
    }

    [Fact]
    public void TryGetPrevious_And_TryGetNext_NavigateHistory()
    {
        var history = new CommandHistory();
        history.Add("Get-Command");
        history.Add("Use-Environment -Name dev");

        Assert.True(history.TryGetPrevious(out var previous1));
        Assert.Equal("Use-Environment -Name dev", previous1);

        Assert.True(history.TryGetPrevious(out var previous2));
        Assert.Equal("Get-Command", previous2);

        Assert.True(history.TryGetPrevious(out var previous3));
        Assert.Equal("Get-Command", previous3);

        Assert.True(history.TryGetNext(out var next1));
        Assert.Equal("Use-Environment -Name dev", next1);

        Assert.True(history.TryGetNext(out var next2));
        Assert.Equal(string.Empty, next2);

        Assert.False(history.TryGetNext(out _));
    }

    [Fact]
    public void Add_IgnoresWhitespace_And_ConsecutiveDuplicate()
    {
        var history = new CommandHistory();
        history.Add("  ");
        history.Add("Get-Command");
        history.Add("get-command");

        Assert.True(history.TryGetPrevious(out var previous));
        Assert.Equal("Get-Command", previous);
        Assert.True(history.TryGetPrevious(out var oldest));
        Assert.Equal("Get-Command", oldest);
    }

    [Fact]
    public void ResetNavigation_StartsFromMostRecent()
    {
        var history = new CommandHistory();
        history.Add("Get-Command");
        history.Add("Get-Help -Name Use-Environment");

        Assert.True(history.TryGetPrevious(out var previous));
        Assert.Equal("Get-Help -Name Use-Environment", previous);

        history.ResetNavigation();

        Assert.True(history.TryGetPrevious(out var resetPrevious));
        Assert.Equal("Get-Help -Name Use-Environment", resetPrevious);
    }

    [Fact]
    public void TryReverseSearch_FindsMostRecentMatch()
    {
        var history = new CommandHistory();
        history.Add("Get-Command");
        history.Add("Use-Environment -Name dev");
        history.Add("Get-Help -Name Get-Command");

        Assert.True(history.TryReverseSearch("get", history.Count - 1, out var match, out var index));
        Assert.Equal("Get-Help -Name Get-Command", match);
        Assert.Equal(2, index);
    }

    [Fact]
    public void TryReverseSearch_CanContinueFromPreviousIndex()
    {
        var history = new CommandHistory();
        history.Add("Get-Command");
        history.Add("Use-Environment -Name dev");
        history.Add("Get-Help -Name Get-Command");

        Assert.True(history.TryReverseSearch("get", history.Count - 1, out var match, out var index));
        Assert.Equal("Get-Help -Name Get-Command", match);
        Assert.Equal(2, index);

        Assert.True(history.TryReverseSearch("get", index - 1, out var olderMatch, out var olderIndex));
        Assert.Equal("Get-Command", olderMatch);
        Assert.Equal(0, olderIndex);
    }

    [Fact]
    public void TryReverseSearch_ReturnsFalseWhenNoMatch()
    {
        var history = new CommandHistory();
        history.Add("Get-Command");

        Assert.False(history.TryReverseSearch("missing", history.Count - 1, out var match, out var index));
        Assert.Equal(string.Empty, match);
        Assert.Equal(-1, index);
    }
}
