namespace DataverseTools.Tests.Templates;

public class ComponentIndexTemplateTests
{
    [Fact]
    public void Render_ContainsKeyUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("ComponentIndexTemplate.html");

        Assert.Contains("Solution Component Index", html, StringComparison.Ordinal);
        Assert.Contains("{{TOTAL_COMPONENTS}}", html, StringComparison.Ordinal);
        Assert.Contains("{{SUMMARY_ITEMS}}", html, StringComparison.Ordinal);
        Assert.Contains("{{NAV_ITEMS}}", html, StringComparison.Ordinal);
        Assert.Contains("{{SECTIONS}}", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_ReplacesTemplateTokens_AndWritesIndexHtml()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"dvt-component-template-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);

        try
        {
            var writerType = TemplateTestReflectionHelper.GetCoreType("DataverseTools.Core.Commands.Solution.SolutionComponentIndexWriter");
            var entryType = TemplateTestReflectionHelper.GetCoreType("DataverseTools.Core.Commands.Solution.SolutionComponentIndexEntry");
            var summaryType = TemplateTestReflectionHelper.GetCoreType("DataverseTools.Core.Commands.Solution.SolutionIndexSummary");

            var writer = Activator.CreateInstance(writerType, nonPublic: true);
            Assert.NotNull(writer);

            var entry = Activator.CreateInstance(
                entryType,
                "Entities",
                "Account",
                "components/Entities/Account.json",
                "https://make.powerapps.com/example");
            Assert.NotNull(entry);

            var entries = Array.CreateInstance(entryType, 1);
            entries.SetValue(entry, 0);

            var summary = Activator.CreateInstance(
                summaryType,
                "dev",
                "https://make.powerapps.com/environments/test",
                "contoso_core",
                "Contoso Core",
                "1.0.0.0",
                Guid.Parse("11111111-1111-1111-1111-111111111111"),
                false,
                true,
                (DateTimeOffset?)new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2024, 1, 2, 0, 0, 0, TimeSpan.Zero));
            Assert.NotNull(summary);

            var writeMethod = writerType.GetMethod("Write");
            Assert.NotNull(writeMethod);
            var indexPath = (string?)writeMethod!.Invoke(writer, [outputDirectory, entries, summary]);
            Assert.NotNull(indexPath);
            Assert.True(File.Exists(indexPath));

            var html = File.ReadAllText(indexPath!);
            Assert.Contains("Total components: <strong>1</strong>", html, StringComparison.Ordinal);
            Assert.Contains("href=\"#entities\"", html, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Open Local File", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{TOTAL_COMPONENTS}}", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{SUMMARY_ITEMS}}", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{NAV_ITEMS}}", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{SECTIONS}}", html, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(outputDirectory))
            {
                Directory.Delete(outputDirectory, recursive: true);
            }
        }
    }
}
