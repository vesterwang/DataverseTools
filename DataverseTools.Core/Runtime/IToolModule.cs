namespace DataverseTools.Core.Runtime;

public interface IToolModule
{
    IEnumerable<IToolCommand> GetCommands();
}
