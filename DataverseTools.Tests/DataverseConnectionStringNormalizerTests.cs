using DataverseTools.Core.Dataverse;

namespace DataverseTools.Tests;

public class DataverseConnectionStringNormalizerTests
{
    [Fact]
    public void Normalize_OAuthInteractive_AddsLoginPromptAndLocalhostRedirectUri()
    {
        var input = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app-id;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("Always", parsed["LoginPrompt"]);
        Assert.Equal("http://localhost", parsed["RedirectUri"]);
        Assert.Equal("app-id", parsed["AppId"]);
    }

    [Fact]
    public void Normalize_OAuthWithNonInteractiveSecret_DoesNotForceInteractivePrompt()
    {
        var input = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.False(parsed.ContainsKey("LoginPrompt"));
        Assert.False(parsed.ContainsKey("RedirectUri"));
        Assert.Equal("app-id", parsed["AppId"]);
    }

    [Fact]
    public void Normalize_NonOAuth_LeavesAuthSpecificKeysUnchanged()
    {
        var input = "AuthType=ClientSecret;Url=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.False(parsed.ContainsKey("LoginPrompt"));
        Assert.False(parsed.ContainsKey("RedirectUri"));
        Assert.Equal("ClientSecret", parsed["AuthType"]);
    }
}
