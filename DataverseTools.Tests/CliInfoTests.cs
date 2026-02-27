using DataverseTools.Cli;
using System.Reflection;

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
        var expected = typeof(CliInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;

        Assert.Equal(expected, version);
    }
}
