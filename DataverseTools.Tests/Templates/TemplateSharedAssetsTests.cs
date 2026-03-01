namespace DataverseTools.Tests.Templates;

public class TemplateSharedAssetsTests
{
    [Fact]
    public void WriteSharedAssets_WritesExpectedFiles()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-template-assets-{Guid.NewGuid():N}");
        try
        {
            TemplateTestReflectionHelper.WriteSharedAssets(tempDirectory);

            Assert.True(File.Exists(Path.Combine(tempDirectory, "SharedStyles.css")));
            Assert.True(File.Exists(Path.Combine(tempDirectory, "SharedScripts.js")));
            Assert.True(File.Exists(Path.Combine(tempDirectory, "TemplateJsHelpers.js")));
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }

    [Fact]
    public void WriteAssets_WritesRequestedTemplateFiles()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-template-assets-{Guid.NewGuid():N}");
        try
        {
            TemplateTestReflectionHelper.WriteAssets(
                tempDirectory,
                "TemplateUiRuntime.js",
                "QueryCollapse.js",
                "FastSearchTemplate.js",
                "SecurityRoleMatrixTemplate.css");

            Assert.True(File.Exists(Path.Combine(tempDirectory, "TemplateUiRuntime.js")));
            Assert.True(File.Exists(Path.Combine(tempDirectory, "QueryCollapse.js")));
            Assert.True(File.Exists(Path.Combine(tempDirectory, "FastSearchTemplate.js")));
            Assert.True(File.Exists(Path.Combine(tempDirectory, "SecurityRoleMatrixTemplate.css")));
        }
        finally
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, recursive: true);
            }
        }
    }
}
