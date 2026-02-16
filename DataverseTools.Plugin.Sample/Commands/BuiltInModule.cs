using DataverseTools.Core.Runtime;
using System.Reflection;

namespace DataverseTools.Plugin.Sample.Commands;

public sealed class BuiltInModule : IToolModule
{
    public IEnumerable<IToolCommand> GetCommands()
    {
        var commandTypes = Assembly.GetExecutingAssembly()
            .GetTypes()
            .Where(type =>
                !type.IsAbstract
                && !type.IsInterface
                && type.IsClass
                && type.Namespace is not null
                && type.Namespace.StartsWith("DataverseTools.Plugin.Sample.Commands", StringComparison.Ordinal)
                && typeof(IToolCommand).IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) is not null)
            .OrderBy(type => type.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var commandType in commandTypes)
        {
            if (Activator.CreateInstance(commandType) is IToolCommand command)
            {
                yield return command;
            }
        }
    }
}