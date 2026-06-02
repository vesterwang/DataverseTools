using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Runtime;

public sealed class CommandContext(
    EnvironmentSession session,
    ToolsConfiguration configuration,
    IConfigurationStore configurationStore,
    IConnectionFactory connectionFactory,
    EarlyBoundInspector earlyBoundInspector,
    TextWriter output)
{
    private ServiceClient? connection;
    internal IReadOnlyCollection<IToolCommand> Commands { get; set; } = [];
    internal IReadOnlyCollection<IToolCommand> AllCommands { get; set; } = [];
    internal Func<string, bool>? UnregisterCommandHandler { get; set; }
    internal Func<string, bool>? RegisterCommandHandler { get; set; }
    internal Func<string, bool>? IsCommandRegisteredHandler { get; set; }
    internal Func<string, CancellationToken, Task<int>>? ExecuteCommandLineHandler { get; set; }
    internal Func<IDisposable>? PauseProgressIndicatorHandler { get; set; }

    public EnvironmentSession Session { get; } = session;
    public ToolsConfiguration Configuration { get; } = configuration;
    public IConfigurationStore ConfigurationStore { get; } = configurationStore;
    public EarlyBoundInspector EarlyBoundInspector { get; } = earlyBoundInspector;
    public TextWriter Output { get; } = output;
    public object ScheduledTaskSyncRoot { get; } = new();

    public EnvironmentDefinition? GetActiveEnvironment()
    {
        if (string.IsNullOrWhiteSpace(Session.ActiveEnvironmentName))
        {
            return null;
        }

        return Configuration.Environments.FirstOrDefault(env =>
            env.Name.Equals(Session.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase));
    }

    public EnvironmentDefinition? GetEnvironmentByName(string environmentName)
    {
        if (string.IsNullOrWhiteSpace(environmentName))
        {
            return null;
        }

        return Configuration.Environments.FirstOrDefault(env =>
            env.Name.Equals(environmentName, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<ServiceClient> GetOrCreateConnectionAsync(CancellationToken cancellationToken)
    {
        if (connection is null)
        {
            connection = await connectionFactory.ConnectAsync(GetRequiredActiveEnvironment(), cancellationToken);
            Session.MarkConnected();
        }

        return connection;
    }

    public EnvironmentDefinition GetRequiredActiveEnvironment()
    {
        var environment = GetActiveEnvironment();
        if (environment is null)
        {
            throw new InvalidOperationException("No active environment selected. Use Use-Environment -Name <environmentName>.");
        }

        return environment;
    }

    public EnvironmentDefinition GetRequiredEnvironmentByName(string environmentName)
    {
        var environment = GetEnvironmentByName(environmentName);
        if (environment is null)
        {
            throw new InvalidOperationException($"Environment '{environmentName}' was not found. Use Add-Environment.");
        }

        return environment;
    }

    public Task<ServiceClient> CreateConnectionForEnvironmentAsync(string environmentName, CancellationToken cancellationToken)
    {
        var environment = GetRequiredEnvironmentByName(environmentName);
        return connectionFactory.ConnectAsync(environment, cancellationToken);
    }

    public void InvalidateConnection()
    {
        connection?.Dispose();
        connection = null;
        Session.MarkDisconnected();
    }

    public bool TryUnregisterCommand(string commandName)
    {
        return UnregisterCommandHandler?.Invoke(commandName) ?? false;
    }

    public bool TryRegisterCommand(string commandName)
    {
        return RegisterCommandHandler?.Invoke(commandName) ?? false;
    }

    public bool IsCommandRegistered(string commandName)
    {
        return IsCommandRegisteredHandler?.Invoke(commandName) ?? false;
    }

    public Task<int> ExecuteCommandLineAsync(string commandLine, CancellationToken cancellationToken)
    {
        if (ExecuteCommandLineHandler is null)
        {
            throw new InvalidOperationException("Command execution handler is not available.");
        }

        return ExecuteCommandLineHandler(commandLine, cancellationToken);
    }

    public IDisposable PauseProgressIndicator()
    {
        return PauseProgressIndicatorHandler?.Invoke() ?? NullDisposable.Instance;
    }

    private sealed class NullDisposable : IDisposable
    {
        public static NullDisposable Instance { get; } = new();

        public void Dispose()
        {
        }
    }
}
