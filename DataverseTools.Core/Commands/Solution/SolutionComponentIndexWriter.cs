using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;

namespace DataverseTools.Core.Commands.Solution;

internal sealed record SolutionComponentIndexEntry(string ComponentType, string ComponentName, string RelativePath, string PowerAppsUrl);

internal sealed record SolutionIndexSummary(
    string EnvironmentName,
    string EnvironmentUrl,
    string SolutionUniqueName,
    string SolutionFriendlyName,
    string Version,
    Guid SolutionId,
    bool IsManaged,
    bool IsVisible,
    DateTimeOffset? LastUpdatedAt,
    DateTimeOffset ExportedAt);

internal sealed class SolutionComponentIndexWriter
{
    private const string TemplateResourceName = "DataverseTools.Core.Commands.Solution.Templates.ComponentIndexTemplate.html";

    private static readonly Lazy<string> Template = new(LoadTemplate);

    public string Write(string unpackFolder, IReadOnlyCollection<SolutionComponentIndexEntry> entries, SolutionIndexSummary summary)
    {
        var indexPath = Path.Combine(unpackFolder, "index.html");
        var groupedEntries = entries
            .OrderBy(entry => entry.ComponentType, StringComparer.OrdinalIgnoreCase)
            .ThenBy(entry => entry.ComponentName, StringComparer.OrdinalIgnoreCase)
            .GroupBy(entry => entry.ComponentType, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var html = Template.Value
            .Replace("{{TOTAL_COMPONENTS}}", entries.Count.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{{SUMMARY_ITEMS}}", BuildSummaryItems(summary), StringComparison.Ordinal)
            .Replace("{{NAV_ITEMS}}", BuildNavItems(groupedEntries), StringComparison.Ordinal)
            .Replace("{{SECTIONS}}", BuildSections(groupedEntries), StringComparison.Ordinal);

        File.WriteAllText(indexPath, html);
        return indexPath;
    }

    private static string LoadTemplate()
    {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(TemplateResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Embedded HTML template '{TemplateResourceName}' was not found.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string BuildSummaryItems(SolutionIndexSummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"        <div><dt>Solution</dt><dd>{HtmlEncode(summary.SolutionUniqueName)}</dd></div>");
        sb.AppendLine($"        <div><dt>Display Name</dt><dd>{HtmlEncode(summary.SolutionFriendlyName)}</dd></div>");
        sb.AppendLine($"        <div><dt>Version</dt><dd>{HtmlEncode(summary.Version)}</dd></div>");
        sb.AppendLine($"        <div><dt>Last Updated</dt><dd>{HtmlEncode(FormatUtc(summary.LastUpdatedAt))}</dd></div>");
        sb.AppendLine($"        <div><dt>Exported At</dt><dd>{HtmlEncode(FormatUtc(summary.ExportedAt))}</dd></div>");
        sb.AppendLine($"        <div><dt>Managed</dt><dd>{(summary.IsManaged ? "Yes" : "No")}</dd></div>");
        sb.AppendLine($"        <div><dt>Visible</dt><dd>{(summary.IsVisible ? "Yes" : "No")}</dd></div>");
        sb.AppendLine($"        <div><dt>Environment</dt><dd>{HtmlEncode(summary.EnvironmentName)}</dd></div>");
        if (Uri.TryCreate(summary.EnvironmentUrl, UriKind.Absolute, out _))
        {
            sb.AppendLine($"        <div><dt>Environment URL</dt><dd class=\"url\"><a href=\"{HtmlEncode(summary.EnvironmentUrl)}\" target=\"_blank\" rel=\"noopener\">{HtmlEncode(summary.EnvironmentUrl)}</a></dd></div>");
        }
        else
        {
            sb.AppendLine($"        <div><dt>Environment URL</dt><dd class=\"url\">{HtmlEncode(summary.EnvironmentUrl)}</dd></div>");
        }

        sb.AppendLine($"        <div><dt>Solution ID</dt><dd><code>{HtmlEncode(summary.SolutionId.ToString("D"))}</code></dd></div>");
        return sb.ToString();
    }

    private static string BuildNavItems(IEnumerable<IGrouping<string, SolutionComponentIndexEntry>> groupedEntries)
    {
        var sb = new StringBuilder();
        foreach (var group in groupedEntries)
        {
            var sectionId = ToSectionId(group.Key);
            sb.AppendLine($"        <li><a href=\"#{HtmlEncode(sectionId)}\">{HtmlEncode(group.Key)} ({group.Count()})</a></li>");
        }

        return sb.ToString();
    }

    private static string BuildSections(IEnumerable<IGrouping<string, SolutionComponentIndexEntry>> groupedEntries)
    {
        var sb = new StringBuilder();
        foreach (var group in groupedEntries)
        {
            var sectionId = ToSectionId(group.Key);
            sb.AppendLine("    <section>");
            sb.AppendLine($"      <h2 id=\"{HtmlEncode(sectionId)}\">{HtmlEncode(group.Key)} ({group.Count()})</h2>");
            sb.AppendLine("      <table>");
            sb.AppendLine("        <thead><tr><th>Name</th><th>Path</th><th>Links</th></tr></thead>");
            sb.AppendLine("        <tbody>");
            foreach (var entry in group)
            {
                var localHref = ToHref(entry.RelativePath);
                sb.AppendLine("          <tr>");
                sb.AppendLine($"            <td class=\"name\">{HtmlEncode(entry.ComponentName)}</td>");
                sb.AppendLine($"            <td class=\"path\"><code>{HtmlEncode(entry.RelativePath)}</code></td>");
                sb.AppendLine($"            <td class=\"links\"><a href=\"{HtmlEncode(localHref)}\">Open Local File</a> | <a href=\"{HtmlEncode(entry.PowerAppsUrl)}\" target=\"_blank\" rel=\"noopener\">Open Power Apps</a></td>");
                sb.AppendLine("          </tr>");
            }

            sb.AppendLine("        </tbody>");
            sb.AppendLine("      </table>");
            sb.AppendLine("    </section>");
        }

        return sb.ToString();
    }

    private static string ToHref(string relativePath)
    {
        var segments = relativePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        return string.Join("/", segments.Select(Uri.EscapeDataString));
    }

    private static string ToSectionId(string componentType)
    {
        var id = componentType.ToLowerInvariant();
        id = Regex.Replace(id, @"[^a-z0-9]+", "-");
        return id.Trim('-');
    }

    private static string HtmlEncode(string value)
    {
        return value
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&#39;", StringComparison.Ordinal);
    }

    private static string FormatUtc(DateTimeOffset? value)
    {
        if (!value.HasValue)
        {
            return "n/a";
        }

        return value.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);
    }
}
