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
}
