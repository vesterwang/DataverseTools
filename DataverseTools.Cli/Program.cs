using DataverseTools.Core.Commands;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

public static class Program
{
	[STAThread]
	public static async Task Main(string[] args)
	{
		var cancellationTokenSource = new CancellationTokenSource();
		Console.CancelKeyPress += (_, eventArgs) =>
		{
			eventArgs.Cancel = true;
			cancellationTokenSource.Cancel();
		};

		var configPath = Path.Combine(Environment.CurrentDirectory, "dataverse.tools.json");
		var configurationStore = new JsonConfigurationStore(configPath);
		var configuration = await configurationStore.LoadAsync(cancellationTokenSource.Token);

		var session = new EnvironmentSession();
		if (!string.IsNullOrWhiteSpace(configuration.ActiveEnvironmentName)
			&& configuration.Environments.Any(environment =>
				environment.Name.Equals(configuration.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase)))
		{
			session.UseEnvironment(configuration.ActiveEnvironmentName);
		}

		var connectionFactory = new DataverseConnectionFactory();
		var earlyBoundInspector = new EarlyBoundInspector();

		var runtime = new CommandRuntime(
			session,
			configuration,
			configurationStore,
			connectionFactory,
			earlyBoundInspector,
			Console.Out);

		runtime.RegisterModule(new BuiltInModule());

		var pluginPath = Path.Combine(Environment.CurrentDirectory, "plugins");
		Directory.CreateDirectory(pluginPath);
		PluginLoader.LoadModules(pluginPath, Console.Out)
			.ToList()
			.ForEach(runtime.RegisterModule);

		if (args.Length > 0)
		{
			var exitCode = await runtime.ExecuteAsync(string.Join(' ', args), cancellationTokenSource.Token);
			Environment.Exit(exitCode);
		}

		Console.WriteLine("DataverseTools CLI - PowerShell-style commands (type 'Get-Command' to list, 'Exit' to quit)");
		while (!cancellationTokenSource.IsCancellationRequested)
		{
			var environmentLabel = session.ActiveEnvironmentName ?? "no-env";
			Console.Write($"Dvt[{environmentLabel}]> ");
			var commandLine = Console.ReadLine();
			if (string.IsNullOrWhiteSpace(commandLine))
			{
				continue;
			}

			if (commandLine.Equals("exit", StringComparison.OrdinalIgnoreCase))
			{
				break;
			}

			await runtime.ExecuteAsync(commandLine, cancellationTokenSource.Token);
		}

	}
}
