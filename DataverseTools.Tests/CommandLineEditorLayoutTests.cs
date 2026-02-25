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
}
