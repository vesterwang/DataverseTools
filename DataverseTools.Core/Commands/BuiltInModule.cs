using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Runtime;
using Microsoft.Crm.Sdk.Messages;
using System.Diagnostics;
using System.Text;

namespace DataverseTools.Core.Commands;

public sealed class BuiltInModule : IToolModule
{
    private static readonly HashSet<string> ProtectedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "Get-Command",
        "List-Command",
        "Query-Command",
        "Delete-Command"
    };

    public IEnumerable<IToolCommand> GetCommands()
    {
        yield return new GetCommandCommand();
        yield return new ListCommandCommand();
        yield return new QueryCommandCommand();
        yield return new DeleteCommandCommand();
        yield return new GetEnvironmentCommand();
        yield return new AddEnvironmentCommand();
        yield return new UseEnvironmentCommand();
        yield return new ConnectEnvironmentCommand();
        yield return new GetEarlyBoundInfoCommand();
        yield return new GenerateEarlyBoundClassesCommand();
        yield return new RenewEarlyBoundClassesCommand();
    }

    private sealed class GetCommandCommand : IToolCommand
    {
        public string Name => "Get-Command";
        public string Description => "Lists all available commands.";
        public string Category => "Core";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var categoryFilter = arguments.TryGetValue("Category", out var requestedCategory)
                ? requestedCategory
                : null;

            var filteredCommands = string.IsNullOrWhiteSpace(categoryFilter)
                ? context.Commands
                : context.Commands.Where(command =>
                    command.Category.Equals(categoryFilter, StringComparison.OrdinalIgnoreCase));

            var groupedCommands = filteredCommands
                .OrderBy(command => command.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
                .GroupBy(command => command.Category, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (groupedCommands.Length == 0)
            {
                await context.Output.WriteLineAsync($"No commands found for category '{categoryFilter}'.");
                return 0;
            }

            var nameColumnWidth = Math.Max(
                "Command".Length,
                groupedCommands
                    .SelectMany(group => group)
                    .Select(command => command.Name.Length)
                    .DefaultIfEmpty(0)
                    .Max());

            var totalCommands = groupedCommands.Sum(group => group.Count());
            await context.Output.WriteLineAsync($"Commands: {totalCommands}");
            await context.Output.WriteLineAsync();

            foreach (var group in groupedCommands)
            {
                await context.Output.WriteLineAsync($"[{group.Key}] ({group.Count()})");
                foreach (var command in group)
                {
                    await context.Output.WriteLineAsync($"{command.Name.PadRight(nameColumnWidth)}  {command.Description}");
                }

                await context.Output.WriteLineAsync();
            }

            return 0;
        }
    }

    private sealed class GetEnvironmentCommand : IToolCommand
    {
        public string Name => "Get-Environment";
        public string Description => "Lists configured Dataverse environments.";
        public string Category => "Environment";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            if (context.Configuration.Environments.Count == 0)
            {
                await context.Output.WriteLineAsync("No environments configured. Use Add-Environment.");
                return 0;
            }

            foreach (var environment in context.Configuration.Environments)
            {
                var marker = string.Equals(environment.Name, context.Session.ActiveEnvironmentName, StringComparison.OrdinalIgnoreCase)
                    ? "*"
                    : " ";
                await context.Output.WriteLineAsync($"{marker} {environment.Name} - {environment.Url}");
            }

            return 0;
        }
    }

    private sealed class ListCommandCommand : IToolCommand
    {
        public string Name => "List-Command";
        public string Description => "Lists active and disabled commands.";
        public string Category => "Core";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            await context.Output.WriteLineAsync("Active commands:");
            var groupedCommands = context.Commands
                .OrderBy(command => command.Category, StringComparer.OrdinalIgnoreCase)
                .ThenBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
                .GroupBy(command => command.Category, StringComparer.OrdinalIgnoreCase);

            var nameColumnWidth = Math.Max(
                "Command".Length,
                context.Commands
                    .Select(command => command.Name.Length)
                    .DefaultIfEmpty(0)
                    .Max());

            foreach (var group in groupedCommands)
            {
                await context.Output.WriteLineAsync($"[{group.Key}] ({group.Count()})");
                foreach (var command in group)
                {
                    await context.Output.WriteLineAsync($"- {command.Name.PadRight(nameColumnWidth)}  Active");
                }

                await context.Output.WriteLineAsync();
            }

            if (context.Configuration.DisabledCommands.Count == 0)
            {
                await context.Output.WriteLineAsync("Disabled commands: <none>");
                return 0;
            }

            await context.Output.WriteLineAsync("Disabled commands:");
            foreach (var commandName in context.Configuration.DisabledCommands.OrderBy(name => name, StringComparer.OrdinalIgnoreCase))
            {
                await context.Output.WriteLineAsync($"- {commandName.PadRight(nameColumnWidth)}  Disabled");
            }

            return 0;
        }
    }

    private sealed class QueryCommandCommand : IToolCommand
    {
        public string Name => "Query-Command";
        public string Description => "Queries command names by keyword.";
        public string Category => "Core";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            if (!arguments.TryGetValue("Name", out var query) || string.IsNullOrWhiteSpace(query))
            {
                await context.Output.WriteLineAsync("Usage: Query-Command -Name <text>");
                return 1;
            }

            var activeMatches = context.Commands
                .Where(command => command.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(command => command.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var disabledMatches = context.Configuration.DisabledCommands
                .Where(commandName => commandName.Contains(query, StringComparison.OrdinalIgnoreCase))
                .OrderBy(commandName => commandName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            if (activeMatches.Length == 0 && disabledMatches.Length == 0)
            {
                await context.Output.WriteLineAsync($"No commands matched '{query}'.");
                return 0;
            }

            if (activeMatches.Length > 0)
            {
                await context.Output.WriteLineAsync("Active matches:");
                foreach (var command in activeMatches)
                {
                    await context.Output.WriteLineAsync($"- {command.Name} [{command.Category}]: {command.Description}");
                }
            }

            if (disabledMatches.Length > 0)
            {
                await context.Output.WriteLineAsync("Disabled matches:");
                foreach (var commandName in disabledMatches)
                {
                    await context.Output.WriteLineAsync($"- {commandName}");
                }
            }

            return 0;
        }
    }

    private sealed class DeleteCommandCommand : IToolCommand
    {
        public string Name => "Delete-Command";
        public string Description => "Disables a command so it is removed from active command list.";
        public string Category => "Core";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            if (!arguments.TryGetValue("Name", out var commandName) || string.IsNullOrWhiteSpace(commandName))
            {
                await context.Output.WriteLineAsync("Usage: Delete-Command -Name <Verb-Noun>");
                return 1;
            }

            if (ProtectedCommands.Contains(commandName))
            {
                await context.Output.WriteLineAsync($"Command '{commandName}' is protected and cannot be deleted.");
                return 1;
            }

            if (context.Configuration.DisabledCommands.Any(name => name.Equals(commandName, StringComparison.OrdinalIgnoreCase)))
            {
                await context.Output.WriteLineAsync($"Command '{commandName}' is already disabled.");
                return 0;
            }

            if (!context.IsCommandRegistered(commandName))
            {
                await context.Output.WriteLineAsync($"Command '{commandName}' was not found in active commands.");
                return 1;
            }

            context.Configuration.DisabledCommands.Add(commandName);
            context.TryUnregisterCommand(commandName);
            await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
            await context.Output.WriteLineAsync($"Command '{commandName}' disabled.");
            return 0;
        }
    }

    private sealed class AddEnvironmentCommand : IToolCommand
    {
        public string Name => "Add-Environment";
        public string Description => "Adds or updates an environment in local configuration.";
        public string Category => "Environment";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            if (!arguments.TryGetValue("Name", out var name) || string.IsNullOrWhiteSpace(name)
                || !arguments.TryGetValue("Url", out var url) || string.IsNullOrWhiteSpace(url))
            {
                await context.Output.WriteLineAsync("Usage: Add-Environment -Name <name> -Url <url> [-ConnectionString <value>] [-EarlyBoundAssemblyPath <path>] [-EarlyBoundNamespace <namespace>]");
                return 1;
            }

            var incoming = BuildEnvironment(arguments, name, url);
            var existing = context.Configuration.Environments.FirstOrDefault(env => env.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                context.Configuration.Environments.Add(incoming);
            }
            else
            {
                context.Configuration.Environments.Remove(existing);
                context.Configuration.Environments.Add(incoming);
            }

            await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
            await context.Output.WriteLineAsync($"Environment '{name}' saved.");
            return 0;
        }

        private static EnvironmentDefinition BuildEnvironment(IReadOnlyDictionary<string, string> arguments, string name, string url)
        {
            arguments.TryGetValue("ConnectionString", out var connectionString);
            arguments.TryGetValue("AuthType", out var authType);
            arguments.TryGetValue("ClientId", out var clientId);
            arguments.TryGetValue("ClientSecret", out var clientSecret);
            arguments.TryGetValue("TenantId", out var tenantId);
            arguments.TryGetValue("Username", out var username);
            arguments.TryGetValue("Password", out var password);
            arguments.TryGetValue("CertificateThumbprint", out var certificateThumbprint);
            arguments.TryGetValue("EarlyBoundAssemblyPath", out var earlyBoundAssemblyPath);
            arguments.TryGetValue("EarlyBoundNamespace", out var earlyBoundNamespace);

            return new EnvironmentDefinition
            {
                Name = name,
                Url = url,
                ConnectionString = connectionString,
                AuthType = authType,
                ClientId = clientId,
                ClientSecret = clientSecret,
                TenantId = tenantId,
                Username = username,
                Password = password,
                CertificateThumbprint = certificateThumbprint,
                EarlyBoundAssemblyPath = earlyBoundAssemblyPath,
                EarlyBoundNamespace = earlyBoundNamespace
            };
        }
    }

    private sealed class UseEnvironmentCommand : IToolCommand
    {
        public string Name => "Use-Environment";
        public string Description => "Sets active environment and saves it as default.";
        public string Category => "Environment";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            if (!arguments.TryGetValue("Name", out var name) || string.IsNullOrWhiteSpace(name))
            {
                await context.Output.WriteLineAsync("Usage: Use-Environment -Name <name>");
                return 1;
            }

            var exists = context.Configuration.Environments.Any(env => env.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (!exists)
            {
                await context.Output.WriteLineAsync($"Environment '{name}' not found.");
                return 1;
            }

            context.Session.UseEnvironment(name);
            context.Configuration.ActiveEnvironmentName = name;
            await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);
            context.InvalidateConnection();
            await context.Output.WriteLineAsync($"Active environment: {name}");
            return 0;
        }
    }

    private sealed class ConnectEnvironmentCommand : IToolCommand
    {
        public string Name => "Connect-Environment";
        public string Description => "Connects to active environment and validates authentication.";
        public string Category => "Environment";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
            var response = (WhoAmIResponse)connection.Execute(new WhoAmIRequest());
            var environment = context.GetRequiredActiveEnvironment();
            await context.Output.WriteLineAsync($"Connected to: {environment.Name} ({environment.Url})");
            await context.Output.WriteLineAsync($"UserId: {response.UserId}");
            await context.Output.WriteLineAsync($"OrganizationId: {response.OrganizationId}");
            return 0;
        }
    }

    private sealed class GetEarlyBoundInfoCommand : IToolCommand
    {
        public string Name => "Get-EarlyBoundInfo";
        public string Description => "Shows early-bound context types for active environment.";
        public string Category => "EarlyBound";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var environment = context.GetRequiredActiveEnvironment();
            var contextTypes = context.EarlyBoundInspector.GetContextTypes(environment);
            if (contextTypes.Count == 0)
            {
                await context.Output.WriteLineAsync("No early-bound context types found. Set EarlyBoundAssemblyPath/EarlyBoundNamespace for the environment.");
                return 0;
            }

            await context.Output.WriteLineAsync($"Early-bound context types in '{environment.Name}':");
            foreach (var type in contextTypes)
            {
                await context.Output.WriteLineAsync($"- {type.FullName}");
            }

            return 0;
        }
    }

    private sealed class GenerateEarlyBoundClassesCommand : IToolCommand
    {
        public string Name => "Generate-EarlyBoundClasses";
        public string Description => "Generates or renews early-bound classes using CrmSvcUtil.exe.";
        public string Category => "EarlyBound";

        public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var environment = context.GetRequiredActiveEnvironment();
            var profile = environment.EarlyBoundGeneration;

            var outputFile = TryGetValue(arguments, "Out")
                ?? TryGetValue(arguments, "OutputFile")
                ?? profile.OutputFile;
            if (string.IsNullOrWhiteSpace(outputFile))
            {
                await context.Output.WriteLineAsync("Usage: Generate-EarlyBoundClasses -Out <path> [-Namespace <namespace>] [-ServiceContextName <name>] [-EntityNamesFilter <comma-separated>] [-GenerateGlobalOptionSets] [-ToolPath <CrmSvcUtil.exe path>] [-Force]");
                await context.Output.WriteLineAsync("Tip: after first successful generation, Renew-EarlyBoundClasses can run without arguments.");
                return 1;
            }

            var outputFilePath = Path.GetFullPath(outputFile, Environment.CurrentDirectory);
            if (File.Exists(outputFilePath) && !HasSwitch(arguments, "Force"))
            {
                await context.Output.WriteLineAsync($"Output file already exists: {outputFilePath}. Use -Force to overwrite.");
                return 1;
            }

            var toolPath = TryGetValue(arguments, "ToolPath") ?? profile.ToolPath;
            var resolvedToolPath = ResolveCrmSvcUtilPath(toolPath);
            if (resolvedToolPath is null)
            {
                await context.Output.WriteLineAsync("CrmSvcUtil.exe was not found.");
                await context.Output.WriteLineAsync("Provide -ToolPath <full path> or set CRM_SVC_UTIL_PATH environment variable.");
                await context.Output.WriteLineAsync("Tip: install Microsoft.CrmSdk.CoreTools and point -ToolPath to CrmSvcUtil.exe.");
                return 1;
            }

            toolPath = resolvedToolPath;

            var targetNamespace = TryGetValue(arguments, "Namespace")
                ?? profile.Namespace
                ?? environment.EarlyBoundNamespace;
            targetNamespace = !string.IsNullOrWhiteSpace(targetNamespace)
                ? targetNamespace
                : environment.EarlyBoundNamespace ?? "DataverseTools.EarlyBound";

            var serviceContextName = TryGetValue(arguments, "ServiceContextName")
                ?? profile.ServiceContextName
                ?? "DataverseContext";

            var entityNamesFilter = TryGetValue(arguments, "EntityNamesFilter") ?? profile.EntityNamesFilter;
            var generateGlobalOptionSets = TryGetBoolean(arguments, "GenerateGlobalOptionSets", profile.GenerateGlobalOptionSets);

            var connectionString = ResolveConnectionString(environment);
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                await context.Output.WriteLineAsync("No connection details available for active environment. Set -ConnectionString on Add-Environment.");
                return 1;
            }

            var outputDirectory = Path.GetDirectoryName(outputFilePath);
            if (!string.IsNullOrWhiteSpace(outputDirectory))
            {
                Directory.CreateDirectory(outputDirectory);
            }

            var crmSvcUtilArguments = new List<string>
            {
                $"/connectionstring:{Quote(connectionString)}",
                $"/out:{Quote(outputFilePath)}",
                $"/namespace:{Quote(targetNamespace)}",
                $"/serviceContextName:{Quote(serviceContextName)}"
            };

            if (!string.IsNullOrWhiteSpace(entityNamesFilter))
            {
                crmSvcUtilArguments.Add($"/entitynamesfilter:{Quote(entityNamesFilter)}");
            }

            if (generateGlobalOptionSets)
            {
                crmSvcUtilArguments.Add("/generateGlobalOptionSets");
            }

            var processStartInfo = new ProcessStartInfo
            {
                FileName = toolPath,
                Arguments = string.Join(' ', crmSvcUtilArguments),
                UseShellExecute = false,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                CreateNoWindow = true,
                WorkingDirectory = Environment.CurrentDirectory
            };

            try
            {
                using var process = Process.Start(processStartInfo);
                if (process is null)
                {
                    await context.Output.WriteLineAsync("Unable to start CrmSvcUtil process.");
                    return 1;
                }

                await context.Output.WriteLineAsync("CrmSvcUtil started. Generating early-bound classes...");
                var progressTask = WriteCrmSvcUtilProgressAsync(process, context.Output, cancellationToken);

                var standardOutput = await process.StandardOutput.ReadToEndAsync(cancellationToken);
                var standardError = await process.StandardError.ReadToEndAsync(cancellationToken);
                await process.WaitForExitAsync(cancellationToken);
                await progressTask;

                if (!string.IsNullOrWhiteSpace(standardOutput))
                {
                    await context.Output.WriteLineAsync(standardOutput.Trim());
                }

                if (!string.IsNullOrWhiteSpace(standardError))
                {
                    await context.Output.WriteLineAsync(standardError.Trim());
                }

                if (process.ExitCode != 0)
                {
                    await context.Output.WriteLineAsync($"CrmSvcUtil failed with exit code {process.ExitCode}.");
                    return process.ExitCode;
                }

                profile.OutputFile = outputFilePath;
                profile.ToolPath = toolPath;
                profile.Namespace = targetNamespace;
                profile.ServiceContextName = serviceContextName;
                profile.EntityNamesFilter = entityNamesFilter;
                profile.GenerateGlobalOptionSets = generateGlobalOptionSets;
                await context.ConfigurationStore.SaveAsync(context.Configuration, cancellationToken);

                await context.Output.WriteLineAsync($"Early-bound classes generated: {outputFilePath}");
                await context.Output.WriteLineAsync("Saved generation arguments for Renew-EarlyBoundClasses.");
                return 0;
            }
            catch (Exception exception)
            {
                await context.Output.WriteLineAsync($"Failed to execute CrmSvcUtil: {exception.Message}");
                return 1;
            }
        }

        private static async Task WriteCrmSvcUtilProgressAsync(Process process, TextWriter output, CancellationToken cancellationToken)
        {
            var startedAt = DateTimeOffset.UtcNow;
            while (!process.HasExited)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                if (process.HasExited)
                {
                    break;
                }

                var elapsed = DateTimeOffset.UtcNow - startedAt;
                await output.WriteLineAsync($"CrmSvcUtil is still running... ({elapsed:mm\\:ss} elapsed)");
            }
        }

        private static bool HasSwitch(IReadOnlyDictionary<string, string> arguments, string key)
        {
            if (!arguments.TryGetValue(key, out var value))
            {
                return false;
            }

            return value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }

        private static string? TryGetValue(IReadOnlyDictionary<string, string> arguments, string key)
        {
            return arguments.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
                ? value
                : null;
        }

        private static string? ResolveCrmSvcUtilPath(string? candidatePath)
        {
            if (!string.IsNullOrWhiteSpace(candidatePath))
            {
                if (File.Exists(candidatePath))
                {
                    return Path.GetFullPath(candidatePath);
                }

                var fullPath = Path.GetFullPath(candidatePath, Environment.CurrentDirectory);
                if (File.Exists(fullPath))
                {
                    return fullPath;
                }

                return null;
            }

            var envPath = Environment.GetEnvironmentVariable("CRM_SVC_UTIL_PATH");
            if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
            {
                return envPath;
            }

            var commonCandidates = new List<string>
            {
                Path.Combine(Environment.CurrentDirectory, "CrmSvcUtil.exe"),
                Path.Combine(Environment.CurrentDirectory, "tools", "CrmSvcUtil.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Microsoft SDKs", "Dynamics 365", "Tools", "CrmSvcUtil.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft SDKs", "Dynamics 365", "Tools", "CrmSvcUtil.exe")
            };

            foreach (var path in commonCandidates.Where(path => !string.IsNullOrWhiteSpace(path)))
            {
                if (File.Exists(path))
                {
                    return path;
                }
            }

            var nugetPackageRoot = Environment.GetEnvironmentVariable("NUGET_PACKAGES");
            if (string.IsNullOrWhiteSpace(nugetPackageRoot))
            {
                nugetPackageRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
            }

            var coreToolsRoot = Path.Combine(nugetPackageRoot, "microsoft.crmsdk.coretools");
            if (Directory.Exists(coreToolsRoot))
            {
                var versionDirectories = Directory.EnumerateDirectories(coreToolsRoot)
                    .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                foreach (var versionDirectory in versionDirectories)
                {
                    var nugetCandidates = new[]
                    {
                        Path.Combine(versionDirectory, "content", "bin", "coretools", "CrmSvcUtil.exe"),
                        Path.Combine(versionDirectory, "content", "bin", "coretools", "x64", "CrmSvcUtil.exe"),
                        Path.Combine(versionDirectory, "tools", "CrmSvcUtil.exe")
                    };

                    foreach (var path in nugetCandidates)
                    {
                        if (File.Exists(path))
                        {
                            return path;
                        }
                    }
                }
            }

            return null;
        }

        private static bool TryGetBoolean(IReadOnlyDictionary<string, string> arguments, string key, bool fallback)
        {
            if (!arguments.TryGetValue(key, out var value))
            {
                return fallback;
            }

            if (value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (value.Equals("false", StringComparison.OrdinalIgnoreCase)
                || value.Equals("0", StringComparison.OrdinalIgnoreCase)
                || value.Equals("no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return fallback;
        }

        private static string ResolveConnectionString(EnvironmentDefinition environment)
        {
            if (!string.IsNullOrWhiteSpace(environment.ConnectionString))
            {
                return environment.ConnectionString;
            }

            var builder = new StringBuilder();
            if (!string.IsNullOrWhiteSpace(environment.AuthType))
            {
                builder.Append($"AuthType={environment.AuthType};");
            }

            builder.Append($"Url={environment.Url};");

            if (!string.IsNullOrWhiteSpace(environment.ClientId))
            {
                builder.Append($"ClientId={environment.ClientId};");
            }

            if (!string.IsNullOrWhiteSpace(environment.ClientSecret))
            {
                builder.Append($"ClientSecret={environment.ClientSecret};");
            }

            if (!string.IsNullOrWhiteSpace(environment.TenantId))
            {
                builder.Append($"TenantId={environment.TenantId};");
            }

            if (!string.IsNullOrWhiteSpace(environment.Username))
            {
                builder.Append($"Username={environment.Username};");
            }

            if (!string.IsNullOrWhiteSpace(environment.Password))
            {
                builder.Append($"Password={environment.Password};");
            }

            if (!string.IsNullOrWhiteSpace(environment.CertificateThumbprint))
            {
                builder.Append($"Thumbprint={environment.CertificateThumbprint};");
            }

            return builder.ToString();
        }

        private static string Quote(string value)
        {
            return $"\"{value.Replace("\"", "\\\"")}\"";
        }
    }

    private sealed class RenewEarlyBoundClassesCommand : IToolCommand
    {
        private readonly GenerateEarlyBoundClassesCommand generateCommand = new();

        public string Name => "Renew-EarlyBoundClasses";
        public string Description => "Alias of Generate-EarlyBoundClasses for renewing early-bound classes.";
        public string Category => "EarlyBound";

        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            var mergedArguments = new Dictionary<string, string>(arguments, StringComparer.OrdinalIgnoreCase)
            {
                ["Force"] = "true"
            };

            return generateCommand.ExecuteAsync(context, mergedArguments, cancellationToken);
        }
    }
}
