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
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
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

    [Fact]
    public void Normalize_ServiceUri_ConvertsToUrl()
    {
        var input = "AuthType=ClientSecret;ServiceUri=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
    }

    [Fact]
    public void Normalize_Url_ConvertsToServiceUri()
    {
        var input = "AuthType=ClientSecret;Url=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
    }

    [Fact]
    public void Normalize_BothUrlAndServiceUri_PreservesUrl()
    {
        var input = "AuthType=OAuth;Url=https://primary.crm.dynamics.com;ServiceUri=https://secondary.crm.dynamics.com;ClientId=app-id;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://secondary.crm.dynamics.com", parsed["ServiceUri"]);
    }

    [Fact]
    public void Normalize_OAuthWithServiceUri_ConvertsToUrlAndAddsInteractivePrompt()
    {
        var input = "AuthType=OAuth;ServiceUri=https://org.crm.dynamics.com;ClientId=app-id;";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
        Assert.Equal("Always", parsed["LoginPrompt"]);
        Assert.Equal("http://localhost", parsed["RedirectUri"]);
    }
}

// Additional tests for all auth types
public class DataverseConnectionStringNormalizerAuthTypesTests
{
    [Fact]
    public void Normalize_ClientSecret_ConvertsUrlToServiceUri()
    {
        var input = "AuthType=ClientSecret;Url=https://org.crm.dynamics.com;ClientId=app-id;ClientSecret=secret;TenantId=tenant-id";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("ClientSecret", parsed["AuthType"]);
        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
        Assert.Equal("app-id", parsed["ClientId"]);
        Assert.Equal("secret", parsed["ClientSecret"]);
        Assert.Equal("tenant-id", parsed["TenantId"]);
    }

    [Fact]
    public void Normalize_Certificate_WithThumbprint_PreservesAllParameters()
    {
        var input = "AuthType=Certificate;ServiceUri=https://org.crm.dynamics.com;ClientId=app-id;Thumbprint=ABC123;TenantId=tenant-id";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("Certificate", parsed["AuthType"]);
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
        Assert.Equal("app-id", parsed["ClientId"]);
        Assert.Equal("ABC123", parsed["Thumbprint"]);
        Assert.Equal("tenant-id", parsed["TenantId"]);
    }

    [Fact]
    public void Normalize_Certificate_WithStoreAndThumbprint_PreservesAllParameters()
    {
        var input = "AuthType=Certificate;Url=https://org.crm.dynamics.com;ClientId=app-id;CertificateStoreName=My;CertificateThumbprint=ABC123;TenantId=tenant-id";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("Certificate", parsed["AuthType"]);
        Assert.True(parsed.ContainsKey("ServiceUri"));
        Assert.False(parsed.ContainsKey("Url"));
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
        Assert.Equal("My", parsed["CertificateStoreName"]);
        Assert.Equal("ABC123", parsed["CertificateThumbprint"]);
    }

    [Fact]
    public void Normalize_AD_PreservesAllParameters()
    {
        var input = "AuthType=AD;Url=http://onprem:5555/OrgName;Domain=CONTOSO;Username=user;Password=pass";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("AD", parsed["AuthType"]);
        Assert.Equal("http://onprem:5555/OrgName", parsed["ServiceUri"]);
        Assert.Equal("CONTOSO", parsed["Domain"]);
        Assert.Equal("user", parsed["Username"]);
        Assert.Equal("pass", parsed["Password"]);
    }

    [Fact]
    public void Normalize_IFD_PreservesAllParameters()
    {
        var input = "AuthType=IFD;Url=https://org.contoso.com;Domain=CONTOSO;Username=user;Password=pass";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("IFD", parsed["AuthType"]);
        Assert.Equal("https://org.contoso.com", parsed["ServiceUri"]);
        Assert.Equal("CONTOSO", parsed["Domain"]);
        Assert.Equal("user", parsed["Username"]);
        Assert.Equal("pass", parsed["Password"]);
    }

    [Fact]
    public void Normalize_Office365_PreservesAllParameters()
    {
        var input = "AuthType=Office365;Url=https://org.crm.dynamics.com;Username=user@tenant.com;Password=pass";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("Office365", parsed["AuthType"]);
        Assert.Equal("https://org.crm.dynamics.com", parsed["ServiceUri"]);
        Assert.Equal("user@tenant.com", parsed["Username"]);
        Assert.Equal("pass", parsed["Password"]);
    }

    [Fact]
    public void Normalize_OAuthWithPassword_DoesNotAddInteractivePrompt()
    {
        var input = "AuthType=OAuth;Url=https://org.crm.dynamics.com;Username=user@tenant.com;Password=pass;ClientId=app-id;RedirectUri=http://localhost";

        var normalized = DataverseConnectionStringNormalizer.Normalize(input);
        var parsed = DataverseConnectionStringNormalizer.Parse(normalized);

        Assert.Equal("OAuth", parsed["AuthType"]);
        Assert.False(parsed.ContainsKey("LoginPrompt") && parsed["LoginPrompt"] == "Always");
        Assert.Equal("pass", parsed["Password"]);
    }
}
