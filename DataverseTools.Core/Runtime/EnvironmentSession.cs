namespace DataverseTools.Core.Runtime;

public sealed class EnvironmentSession
{
    public string? ActiveEnvironmentName { get; private set; }
    public bool HasActiveConnection { get; private set; }

    public void UseEnvironment(string environmentName)
    {
        ActiveEnvironmentName = environmentName;
        HasActiveConnection = false;
    }

    public void MarkConnected()
    {
        HasActiveConnection = true;
    }

    public void MarkDisconnected()
    {
        HasActiveConnection = false;
    }
}
