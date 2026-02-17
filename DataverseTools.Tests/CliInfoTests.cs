using DataverseTools.Cli;

namespace DataverseTools.Tests;

public class CliInfoTests
{
    [Fact]
    public void GetHelpText_IncludesUsageAndExamples()
    {
        var help = CliInfo.GetHelpText();

        Assert.Contains("Usage:", help);
        Assert.Contains("dataverse-tools", help);
        Assert.Contains("Get-Help -Name <Verb-Noun>", help);
    }

    [Fact]
    public void GetVersion_UsesInformationalVersion()
    {
        var version = CliInfo.GetVersion();

        Assert.Equal("0.1.0", version);
    }
}
