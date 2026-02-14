using DataverseTools.Plugin.Sample;

namespace DataverseTools.Tests;

public class SampleModuleTests
{
    [Fact]
    public void GetCommands_ContainsWhoAmICommand()
    {
        var module = new SampleModule();

        var commandNames = module.GetCommands().Select(command => command.Name).ToArray();

        Assert.Contains("Get-WhoAmI", commandNames);
    }
}
