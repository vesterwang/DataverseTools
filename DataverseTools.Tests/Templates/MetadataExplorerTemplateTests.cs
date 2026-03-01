using DataverseTools.Core.Commands.Core;

namespace DataverseTools.Tests.Templates;

public class MetadataExplorerTemplateTests
{
    [Fact]
    public void Render_ContainsKeyUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("MetadataExplorerTemplate.html");

        Assert.Contains("id=\"solutionSelect\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"searchInput\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"queryCollapseButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"querySection\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"tableList\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"detailContent\"", html, StringComparison.Ordinal);
        Assert.Contains("MetadataExplorerTemplate.js", html, StringComparison.Ordinal);
        Assert.Contains("QueryCollapse.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateUiRuntime.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateJsHelpers.js", html, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildHtml_ReplacesEnvironmentInfoToken()
    {
        var html = TemplateTestReflectionHelper.InvokeBuildHtml(
            typeof(OpenMetadataExplorerCommand),
            "BrowserMetadataExplorerUiRunner",
            "dev",
            "https://org.crm.dynamics.com");

        Assert.Contains("Environment: <strong>dev</strong>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ENVIRONMENT_INFO_HTML}}", html, StringComparison.Ordinal);
    }
}
