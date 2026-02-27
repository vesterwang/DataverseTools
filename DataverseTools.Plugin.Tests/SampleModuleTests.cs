using DataverseTools.Core.Runtime;

namespace DataverseTools.Plugin.Tests;

public class SampleModuleTests
{
    [Fact]
    public void GetCommands_ContainsWhoAmICommand()
    {
        var pluginsDirectory = Path.Combine(Path.GetTempPath(), $"dvt-plugin-{Guid.NewGuid():N}");
        Directory.CreateDirectory(pluginsDirectory);

        try
        {
            var sourceAssemblyPath = Path.Combine(AppContext.BaseDirectory, "DataverseTools.Plugin.Sample.dll");
            Assert.True(File.Exists(sourceAssemblyPath), $"Sample plugin assembly not found: {sourceAssemblyPath}");
            File.Copy(sourceAssemblyPath, Path.Combine(pluginsDirectory, "DataverseTools.Plugin.Sample.dll"), overwrite: true);

            var output = new StringWriter();
            var module = PluginLoader.LoadModules(pluginsDirectory, output)
                .Single(loadedModule => loadedModule.GetType().Name == "BuiltInModule");

            var commandNames = module.GetCommands().Select(command => command.Name).ToArray();
            var categories = module.GetCommands().Select(command => command.GetCategory()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            Assert.Contains("Get-WhoAmI", commandNames);
            Assert.Contains("Import-AccountsFromCsv", commandNames);
            Assert.Contains("Import-AccountsFromExcel", commandNames);
            Assert.Contains("Export-AccountsToCsv", commandNames);
            Assert.Contains("Plugins.Commands", categories);
            Assert.Contains("Plugins.Import", categories);
            Assert.Contains("Plugins.Export", categories);
        }
        finally
        {
            Directory.Delete(pluginsDirectory, recursive: true);
        }
    }
}


