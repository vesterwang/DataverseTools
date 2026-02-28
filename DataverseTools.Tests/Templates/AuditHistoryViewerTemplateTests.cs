using DataverseTools.Core.Commands.Core;

namespace DataverseTools.Tests.Templates;

public class AuditHistoryViewerTemplateTests
{
    [Fact]
    public void Render_ContainsExpectedUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("AuditHistoryViewerTemplate.html");

        Assert.Contains("id=\"queryEditor\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"query\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"queryCollapseButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"querySection\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"newQueryButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"saveQueryButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"openQueryButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"exampleQuerySelect\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"insertExampleButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"openQueryFileInput\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"queryFileStatus\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"metadataStatus\"", html, StringComparison.Ordinal);
        Assert.Contains("Metadata is still loading", html, StringComparison.Ordinal);
        Assert.Contains("Accounts with alias", html, StringComparison.Ordinal);
        Assert.Contains("Deleted records", html, StringComparison.Ordinal);
        Assert.Contains("WHERE operation = 3", html, StringComparison.Ordinal);
        Assert.Contains("Select up to 10 fields", html, StringComparison.Ordinal);
        Assert.Contains("initializeQueryCollapse", html, StringComparison.Ordinal);
        Assert.Contains("updateDetailPanelMode", html, StringComparison.Ordinal);
        Assert.Contains("/api/restore", html, StringComparison.Ordinal);
        Assert.Contains("/api/audit-row", html, StringComparison.Ordinal);
        Assert.Contains("restore-audit-button", html, StringComparison.Ordinal);
        Assert.Contains("id=\"resultsTable\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"paginationContainer\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"prevButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"nextButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"jumpPage\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"jumpButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"meta\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"eventFilterSelect\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"viewListButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"viewTimelineButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"historySummary\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"workspace\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"dvt-metadata-explorer dvt-audit-history\"", html, StringComparison.Ordinal);
        Assert.Contains("timeline-legend", html, StringComparison.Ordinal);
        Assert.Contains("getSnakePosition", html, StringComparison.Ordinal);
        Assert.Contains("<details open", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<style>", html, StringComparison.Ordinal);
        Assert.Contains("loader.min.js", html, StringComparison.Ordinal);
        Assert.Contains("getCompletionTokenPrefix", html, StringComparison.Ordinal);
        Assert.Contains("shouldIncludeUnqualifiedFieldSuggestions", html, StringComparison.Ordinal);
        Assert.Contains("range: completionRange", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"sequenceSelect\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"pageSizeSelect\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("id=\"viewModeSelect\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildHtml_ReplacesRuntimeTokens()
    {
        var html = TemplateTestReflectionHelper.InvokeBuildHtml(
            typeof(OpenAuditHistoryViewerCommand),
            "BrowserAuditHistoryViewerUiRunner",
            100,
            "dev",
            "https://org.crm.dynamics.com");

        Assert.Contains("Environment: <strong>dev</strong>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("{{ENVIRONMENT_INFO_HTML}}", html, StringComparison.Ordinal);
        Assert.DoesNotContain("__DEFAULT_PAGE_SIZE__", html, StringComparison.Ordinal);
        Assert.DoesNotContain("__DEFAULT_QUERY_JSON__", html, StringComparison.Ordinal);
        Assert.DoesNotContain("__ENVIRONMENT_URL_JSON__", html, StringComparison.Ordinal);
    }
}
