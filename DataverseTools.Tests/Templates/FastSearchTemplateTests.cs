using DataverseTools.Core.Commands.Core;

namespace DataverseTools.Tests.Templates;

public class FastSearchTemplateTests
{
    [Fact]
    public void Render_ContainsKeyUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("FastSearchTemplate.html");

        Assert.Contains("id=\"searchBtn\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"queryEditor\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"queryCollapseButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"querySection\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"metadataStatus\"", html, StringComparison.Ordinal);
        Assert.Contains("Metadata is still loading", html, StringComparison.Ordinal);
        Assert.Contains("id=\"resultsTable\"", html, StringComparison.Ordinal);
        Assert.Contains("FastSearchTemplate.js", html, StringComparison.Ordinal);
        Assert.Contains("QueryCollapse.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateUiRuntime.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateJsHelpers.js", html, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildHtml_ReplacesRuntimeTokens()
    {
        var html = TemplateTestReflectionHelper.InvokeBuildHtml(
            typeof(OpenFastSearchCommand),
            "BrowserFastSearchUiRunner",
            25,
            "dev",
            "https://org.crm.dynamics.com");

        Assert.Contains("Environment: <strong>dev</strong>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ENVIRONMENT_INFO_HTML}}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("__DEFAULT_PAGE_SIZE__", html, StringComparison.Ordinal);
        Assert.DoesNotContain("__ENVIRONMENT_URL_JSON__", html, StringComparison.Ordinal);
    }
}
