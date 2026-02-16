using System.Reflection;
using DataverseTools.Core.Commands;

namespace DataverseTools.Core.Runtime;

public static class PluginLoader
{
    public static IEnumerable<IToolModule> LoadModules(string pluginDirectory, TextWriter output)
    {
        if (!Directory.Exists(pluginDirectory))
        {
            yield break;
        }

        foreach (var assemblyPath in Directory.EnumerateFiles(pluginDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            Assembly? assembly = null;
            try
            {
                assembly = Assembly.LoadFrom(assemblyPath);
            }
            catch (Exception exception)
            {
                output.WriteLine($"Unable to load plugin assembly '{Path.GetFileName(assemblyPath)}': {exception.Message}");
            }

            if (assembly is null)
            {
                continue;
            }

            foreach (var module in CreateModules(assembly, output))
            {
                yield return module;
            }
        }
    }

    private static IEnumerable<IToolModule> CreateModules(Assembly assembly, TextWriter output)
    {
        var moduleType = typeof(IToolModule);
        var concreteTypes = assembly.GetTypes()
            .Where(type => moduleType.IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false })
            .ToArray();

        var hasLoadedModule = false;

        foreach (var concreteType in concreteTypes)
        {
            IToolModule? module = null;
            try
            {
                module = Activator.CreateInstance(concreteType) as IToolModule;
            }
            catch (Exception exception)
            {
                output.WriteLine($"Unable to activate plugin module '{concreteType.Name}': {exception.Message}");
            }

            if (module is not null)
            {
                hasLoadedModule = true;
                yield return module;
            }
        }

        if (hasLoadedModule)
        {
            yield break;
        }

        var hasCommandTypes = assembly.GetTypes()
            .Any(type =>
                !type.IsAbstract
                && !type.IsInterface
                && type.IsClass
                && typeof(IToolCommand).IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) is not null);

        if (hasCommandTypes)
        {
            yield return new BuiltInModule(assembly);
        }
    }
}
