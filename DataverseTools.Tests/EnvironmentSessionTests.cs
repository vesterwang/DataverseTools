using DataverseTools.Core.Runtime;

namespace DataverseTools.Tests;

public class EnvironmentSessionTests
{
    [Fact]
    public void UseEnvironment_SetsActiveEnvironmentName()
    {
        var session = new EnvironmentSession();

        session.UseEnvironment("dev");

        Assert.Equal("dev", session.ActiveEnvironmentName);
    }

    [Fact]
    public void MarkConnected_SetsHasActiveConnectionTrue()
    {
        var session = new EnvironmentSession();

        session.MarkConnected();

        Assert.True(session.HasActiveConnection);
    }

    [Fact]
    public void UseEnvironment_ClearsConnectionState()
    {
        var session = new EnvironmentSession();
        session.MarkConnected();

        session.UseEnvironment("dev");

        Assert.False(session.HasActiveConnection);
    }

    [Fact]
    public void MarkDisconnected_SetsHasActiveConnectionFalse()
    {
        var session = new EnvironmentSession();
        session.MarkConnected();

        session.MarkDisconnected();

        Assert.False(session.HasActiveConnection);
    }
}
