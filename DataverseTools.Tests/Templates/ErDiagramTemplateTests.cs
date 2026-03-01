using DataverseTools.Core.Dataverse;

namespace DataverseTools.Tests.Templates;

public class ErDiagramTemplateTests
{
    [Fact]
    public void Render_ContainsKeyUiElements()
    {
        var html = TemplateTestReflectionHelper.RenderTemplate("ErDiagramTemplate.html");

        Assert.Contains("id=\"diagram\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"entityList\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"fit\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"saveDiagram\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"closeButton\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"progressContainer\"", html, StringComparison.Ordinal);
        Assert.Contains("ErDiagramTemplate.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateJsHelpers.js", html, StringComparison.Ordinal);
        Assert.Contains("TemplateUiRuntime.js", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Write_ReplacesTemplateTokens_AndWritesHtml()
    {
        var outputDirectory = Path.Combine(Path.GetTempPath(), $"dvt-er-template-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDirectory);
        var outputPath = Path.Combine(outputDirectory, "diagram.html");

        try
        {
            var writerType = TemplateTestReflectionHelper.GetCoreType("DataverseTools.Core.Commands.Solution.SolutionErDiagramHtmlWriter");
            var writer = Activator.CreateInstance(writerType, nonPublic: true);
            Assert.NotNull(writer);

            var model = new SolutionErDiagramModel(
                [
                    new SolutionErEntity(
                        "account",
                        "Account",
                        "Account",
                        [new SolutionErField("name", "Name", "StringType")])
                ],
                []);

            var writeMethod = writerType.GetMethod("Write");
            Assert.NotNull(writeMethod);
            var resultPath = (string?)writeMethod!.Invoke(writer, [outputPath, "contoso_core", "dev", model, true]);
            Assert.Equal(outputPath, resultPath);
            Assert.True(File.Exists(outputPath));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "ErDiagramTemplate.js")));
            Assert.True(File.Exists(Path.Combine(outputDirectory, "TemplateUiRuntime.js")));

            var html = File.ReadAllText(outputPath);
            Assert.Contains("ER Diagram - contoso_core", html, StringComparison.Ordinal);
            Assert.DoesNotContain("Solution: <strong id=\"activeSolution\">", html, StringComparison.Ordinal);
            Assert.Contains("Environment: <strong>dev</strong> | URL: <em>&lt;url unavailable&gt;</em>", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{SOLUTION_NAME}}", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{ENVIRONMENT_INFO_HTML}}", html, StringComparison.Ordinal);
            Assert.DoesNotContain("{{DATA_JSON}}", html, StringComparison.Ordinal);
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
