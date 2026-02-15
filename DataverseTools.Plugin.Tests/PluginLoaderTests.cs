using DataverseTools.Core.Runtime;

namespace DataverseTools.Plugin.Tests;

public class PluginLoaderTests
{
    [Fact]
    public void LoadModules_WhenDirectoryMissing_ReturnsEmpty()
    {
        var output = new StringWriter();
        var modules = PluginLoader.LoadModules(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")), output).ToArray();

        Assert.Empty(modules);
    }

    [Fact]
    public void LoadModules_LoadsSampleModuleFromAssembly()
    {
        var tempDirectory = Path.Combine(Path.GetTempPath(), $"dvt-plugin-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDirectory);

        try
        {
            var sourceAssemblyPath = Path.Combine(AppContext.BaseDirectory, "DataverseTools.Plugin.Sample.dll");
            Assert.True(File.Exists(sourceAssemblyPath), $"Sample plugin assembly not found: {sourceAssemblyPath}");
            var destinationAssemblyPath = Path.Combine(tempDirectory, Path.GetFileName(sourceAssemblyPath));
            File.Copy(sourceAssemblyPath, destinationAssemblyPath, overwrite: true);

            var output = new StringWriter();
            var modules = PluginLoader.LoadModules(tempDirectory, output).ToArray();

            Assert.NotEmpty(modules);
            Assert.Contains(modules, module => module.GetType().Name == "GetWhoAmICommand");
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }
}
