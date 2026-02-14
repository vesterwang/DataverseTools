using DataverseTools.Core.Runtime;
using DataverseTools.Plugin.Sample;

namespace DataverseTools.Tests;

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
            var sourceAssemblyPath = typeof(SampleModule).Assembly.Location;
            var destinationAssemblyPath = Path.Combine(tempDirectory, Path.GetFileName(sourceAssemblyPath));
            File.Copy(sourceAssemblyPath, destinationAssemblyPath, overwrite: true);

            var output = new StringWriter();
            var modules = PluginLoader.LoadModules(tempDirectory, output).ToArray();

            Assert.NotEmpty(modules);
            Assert.Contains(modules, module => module.GetType().Name == nameof(SampleModule));
        }
        finally
        {
            Directory.Delete(tempDirectory, recursive: true);
        }
    }
}
