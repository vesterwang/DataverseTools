using DataverseTools.Core.Runtime;
using System.Reflection;

namespace DataverseTools.Core.Commands;

public sealed class BuiltInModule : IToolModule
{
    private readonly Assembly _assembly;

    public BuiltInModule()
        : this(Assembly.GetExecutingAssembly())
    {
    }

    public BuiltInModule(Assembly assembly)
    {
        _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
    }

    public IEnumerable<IToolCommand> GetCommands()
    {
        var commandTypes = _assembly
            .GetTypes()
            .Where(type =>
                !type.IsAbstract
                && !type.IsInterface
                && type.IsClass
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
