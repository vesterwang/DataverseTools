using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;

namespace DataverseTools.Tests;

public class AbstractionsTests
{
    [Fact]
    public void EnvironmentDefinition_HasDefaultEarlyBoundGenerationProfile()
    {
        var environment = new EnvironmentDefinition
        {
            Name = "dev",
            Url = "https://org.crm.dynamics.com"
        };

        Assert.NotNull(environment.EarlyBoundGeneration);
    }

    [Fact]
    public void EarlyBoundGenerationProfile_DefaultGenerateGlobalOptionSetsIsFalse()
    {
        var profile = new EarlyBoundGenerationProfile();

        Assert.False(profile.GenerateGlobalOptionSets);
    }

    [Fact]
    public void ToolsConfiguration_DefaultEnvironmentsListIsEmpty()
    {
        var configuration = new ToolsConfiguration();

        Assert.Empty(configuration.Environments);
    }
}
