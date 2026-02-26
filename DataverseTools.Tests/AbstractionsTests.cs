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
            Name = "dev"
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

    [Fact]
    public void EnvironmentDefinition_GetDisplayUrl_WithUrl_ReturnsUrl()
    {
        var environment = new EnvironmentDefinition
        {
            Name = "dev",
            ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app-id;"
        };

        var displayUrl = environment.GetDisplayUrl();

        Assert.Equal("https://org.crm.dynamics.com", displayUrl);
    }

    [Fact]
    public void EnvironmentDefinition_GetDisplayUrl_WithServiceUri_ReturnsServiceUri()
    {
        var environment = new EnvironmentDefinition
        {
            Name = "dev",
            ConnectionString = "AuthType=ClientSecret;ServiceUri=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;"
        };

        var displayUrl = environment.GetDisplayUrl();

        Assert.Equal("https://org.crm.dynamics.com", displayUrl);
    }

    [Fact]
    public void EnvironmentDefinition_GetDisplayUrl_WithoutUrl_ReturnsUnavailable()
    {
        var environment = new EnvironmentDefinition
        {
            Name = "dev",
            ConnectionString = "AuthType=OAuth;ClientId=app-id;"
        };

        var displayUrl = environment.GetDisplayUrl();

        Assert.Equal("<url unavailable>", displayUrl);
    }
}
