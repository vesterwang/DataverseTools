namespace DataverseTools.Tests;

public class CommandLineEditorLayoutTests
{
    [Theory]
    [InlineData("", 0, 80, 1)]
    [InlineData("Dvt[no-env]> ", 0, 80, 1)]
    [InlineData("1234567890", 0, 10, 2)]
    [InlineData("12345678901", 0, 10, 2)]
    [InlineData("12345", 8, 10, 2)]
    public void CalculateRenderedLineCount_ReturnsExpectedValue(string text, int startLeft, int bufferWidth, int expected)
    {
        var lineCount = global::CommandLineEditor.CalculateRenderedLineCount(text, startLeft, bufferWidth);

        Assert.Equal(expected, lineCount);
    }

    [Theory]
    [InlineData(0, 0, 0, 10, 0, 0)]
    [InlineData(0, 0, 9, 10, 9, 0)]
    [InlineData(0, 0, 10, 10, 0, 1)]
    [InlineData(3, 5, 7, 10, 0, 6)]
    public void CalculateCursorPosition_ReturnsExpectedPosition(int startLeft, int startTop, int contentLength, int bufferWidth, int expectedLeft, int expectedTop)
    {
        var position = global::CommandLineEditor.CalculateCursorPosition(startLeft, startTop, contentLength, bufferWidth);

        Assert.Equal(expectedLeft, position.Left);
        Assert.Equal(expectedTop, position.Top);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(3, 3, true)]
    [InlineData(2, 5, false)]
    [InlineData(-1, 3, false)]
    [InlineData(3, -1, false)]
    public void CanWriteCharacterInPlace_ReturnsExpectedValue(int cursorIndex, int inputLength, bool expected)
    {
        var canWriteInPlace = global::CommandLineEditor.CanWriteCharacterInPlace(cursorIndex, inputLength);

        Assert.Equal(expected, canWriteInPlace);
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(4, 4, true)]
    [InlineData(0, 0, false)]
    [InlineData(2, 5, false)]
    [InlineData(-1, 3, false)]
    [InlineData(3, -1, false)]
    public void CanBackspaceInPlace_ReturnsExpectedValue(int cursorIndex, int inputLength, bool expected)
    {
        var canBackspaceInPlace = global::CommandLineEditor.CanBackspaceInPlace(cursorIndex, inputLength);

        Assert.Equal(expected, canBackspaceInPlace);
    }

    [Fact]
    public void ResolveCommandForTabCompletion_MatchesByCommandName()
    {
        var command = new CommandWithAlias();
        var result = global::CommandLineEditor.ResolveCommandForTabCompletion([command], "Test-Args");

        Assert.Same(command, result);
    }

    [Fact]
    public void ResolveCommandForTabCompletion_MatchesByAlias()
    {
        var command = new CommandWithAlias();
        var result = global::CommandLineEditor.ResolveCommandForTabCompletion([command], "ta");

        Assert.Same(command, result);
    }

    [Fact]
    public void ResolveCommandForTabCompletion_ReturnsNullWhenNoMatch()
    {
        var command = new CommandWithAlias();
        var result = global::CommandLineEditor.ResolveCommandForTabCompletion([command], "missing");

        Assert.Null(result);
    }

    [Fact]
    public void ResolveCompletionPrefix_CommandCycle_KeepsOriginalPrefix()
    {
        var resolved = global::CommandLineEditor.ResolveCompletionPrefix(
            "Import-AccountsFromCsv",
            CompletionMode.Command,
            null,
            CompletionMode.Command,
            "import",
            null,
            ["Import-AccountsFromCsv", "Import-AccountsFromExcel"]);

        Assert.Equal("import", resolved);
    }

    [Fact]
    public void ResolveCompletionPrefix_ArgumentCycle_KeepsOriginalPrefix()
    {
        var resolved = global::CommandLineEditor.ResolveCompletionPrefix(
            "-Path",
            CompletionMode.Argument,
            "Import-AccountsFromCsv",
            CompletionMode.Argument,
            string.Empty,
            "Import-AccountsFromCsv",
            ["-Path", "-HasHeader"]);

        Assert.Equal(string.Empty, resolved);
    }

    [Fact]
    public void ResolveCompletionPrefix_DifferentMode_ReturnsCurrentPrefix()
    {
        var resolved = global::CommandLineEditor.ResolveCompletionPrefix(
            "import",
            CompletionMode.Command,
            null,
            CompletionMode.Argument,
            string.Empty,
            "Import-AccountsFromCsv",
            ["-Path", "-HasHeader"]);

        Assert.Equal("import", resolved);
    }

    [Fact]
    public void TryResolveArgumentValueCompletion_WithValuePrefix_ReturnsArgumentAndPrefix()
    {
        var resolved = global::CommandLineEditor.TryResolveArgumentValueCompletion(
            ["Use-Environment", "-Name", "de"],
            endsWithSpace: false,
            out var argumentKey,
            out var valuePrefix);

        Assert.True(resolved);
        Assert.Equal("Name", argumentKey);
        Assert.Equal("de", valuePrefix);
    }

    [Fact]
    public void TryResolveArgumentValueCompletion_AfterArgumentKeySpace_ReturnsEmptyPrefix()
    {
        var resolved = global::CommandLineEditor.TryResolveArgumentValueCompletion(
            ["Use-Environment", "-Name"],
            endsWithSpace: true,
            out var argumentKey,
            out var valuePrefix);

        Assert.True(resolved);
        Assert.Equal("Name", argumentKey);
        Assert.Equal(string.Empty, valuePrefix);
    }

    [Fact]
    public void TryResolveArgumentValueCompletion_WhileTypingArgumentName_ReturnsFalse()
    {
        var resolved = global::CommandLineEditor.TryResolveArgumentValueCompletion(
            ["Use-Environment", "-Na"],
            endsWithSpace: false,
            out _,
            out _);

        Assert.False(resolved);
    }

    private sealed class CommandWithAlias : DataverseTools.Core.Runtime.IToolCommand
    {
        public string Name => "Test-Args";
        public IReadOnlyList<string> Aliases => ["ta"];
        public string Description => "Test command.";
        public string Usage => "Usage: Test-Args -Name <value>";

        [DataverseTools.Core.Runtime.CommandArgument("Name")]
        public Task<int> ExecuteAsync(
            DataverseTools.Core.Runtime.CommandContext context,
            IReadOnlyDictionary<string, string> arguments,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }
    }
}
