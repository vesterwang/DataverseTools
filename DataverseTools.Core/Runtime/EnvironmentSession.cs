namespace DataverseTools.Core.Runtime;

public sealed class EnvironmentSession
{
    public string? ActiveEnvironmentName { get; private set; }

    public void UseEnvironment(string environmentName)
    {
        ActiveEnvironmentName = environmentName;
    }
}
