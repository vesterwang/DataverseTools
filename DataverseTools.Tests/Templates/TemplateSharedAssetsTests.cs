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
}
