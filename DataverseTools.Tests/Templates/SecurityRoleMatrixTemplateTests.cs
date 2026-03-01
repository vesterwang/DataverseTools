using DataverseTools.Core.Commands.Core;

namespace DataverseTools.Tests.Templates;

public class SecurityRoleMatrixTemplateTests
{
    [Fact]
    public void Render_ContainsKeyUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("SecurityRoleMatrixTemplate.html");

        Assert.Contains("id=\"solutionSelect\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"roleSearchInput\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"tableSearchInput\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"roleList\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"compareButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"detailContent\"", html, StringComparison.Ordinal);
        Assert.Contains("SecurityRoleMatrixTemplate.css", html, StringComparison.Ordinal);
        Assert.Contains("SecurityRoleMatrixTemplate.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateUiRuntime.js", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<style>", html, StringComparison.Ordinal);
        Assert.Contains("TemplateJsHelpers.js", html, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildHtml_ReplacesEnvironmentInfoToken()
    {
        var html = TemplateTestReflectionHelper.InvokeBuildHtml(
            typeof(OpenSecurityRoleMatrixCommand),
            "BrowserSecurityRoleMatrixUiRunner",
            "dev",
            "https://org.crm.dynamics.com");

        Assert.Contains("Environment: <strong>dev</strong>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ENVIRONMENT_INFO_HTML}}", html, StringComparison.Ordinal);
    }
}

