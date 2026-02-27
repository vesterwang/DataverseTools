using DataverseTools.Core.Runtime;

namespace DataverseTools.Tests;

public class ProgramPromptColorTests
{
    [Fact]
    public void GetEnvironmentPromptColor_ReturnsRed_WhenDisconnected()
    {
        var session = new EnvironmentSession();

        var color = Program.GetEnvironmentPromptColor(session);

        Assert.Equal(ConsoleColor.Red, color);
    }

    [Fact]
    public void GetEnvironmentPromptColor_ReturnsGreen_WhenConnected()
    {
        var session = new EnvironmentSession();
        session.MarkConnected();

        var color = Program.GetEnvironmentPromptColor(session);

        Assert.Equal(ConsoleColor.Green, color);
    }
}
