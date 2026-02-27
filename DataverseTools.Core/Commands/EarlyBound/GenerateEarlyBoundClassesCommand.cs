using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using System.Diagnostics;

namespace DataverseTools.Core.Commands.EarlyBound;

public sealed class GenerateEarlyBoundClassesCommand : IToolCommand, IArgumentValueCompletionProvider
{
    public string Name => "Generate-EarlyBoundClasses";
    public string Description => "Generates or renews early-bound classes using CrmSvcUtil.exe.";
    public string Usage => "Usage: Generate-EarlyBoundClasses -Out <path> [-Namespace <namespace>] [-ServiceContextName <name>] [-EntityNamesFilter <comma-separated>] [-GenerateGlobalOptionSets] [-ToolPath <CrmSvcUtil.exe path>] [-Force]";

    [CommandArgument("Out", Aliases = new[] { "OutputFile" })]
    [CommandArgument("Namespace")]
    [CommandArgument("ServiceContextName")]
    [CommandArgument("EntityNamesFilter")]
    [CommandArgument("ToolPath")]
    [CommandArgument("Force", ValueType = typeof(bool))]
    [CommandArgument("GenerateGlobalOptionSets", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var environment = context.GetRequiredActiveEnvironment();
        var profile = environment.EarlyBoundGeneration;

        arguments.TryGetValue<string>(out var outputFile, "Out", "OutputFile");
        outputFile ??= profile.OutputFile;
        if (string.IsNullOrWhiteSpace(outputFile))
        {
            await context.Output.WriteLineAsync(Usage);
            await context.Output.WriteLineAsync("Tip: after first successful generation, Renew-EarlyBoundClasses can run without arguments.");
            return 1;
        }

        var outputFilePath = Path.GetFullPath(outputFile, System.Environment.CurrentDirectory);
        var forceOverwrite = arguments.TryGetValue<bool>(out var forceValue, "Force") && forceValue;
        if (File.Exists(outputFilePath) && !forceOverwrite)
        {
            await context.Output.WriteLineAsync($"Output file already exists: {outputFilePath}. Use -Force to overwrite.");
            return 1;
        }

        arguments.TryGetValue<string>(out var toolPath, "ToolPath");
        toolPath ??= context.Configuration.EarlyBoundToolPath ?? profile.ToolPath;
        var resolvedToolPath = ResolveCrmSvcUtilPath(toolPath);
        if (resolvedToolPath is null)
        {
            await context.Output.WriteLineAsync("CrmSvcUtil.exe was not found.");
            await context.Output.WriteLineAsync("Provide -ToolPath <full path> or set CRM_SVC_UTIL_PATH environment variable.");
            await context.Output.WriteLineAsync("Tip: install Microsoft.CrmSdk.CoreTools and point -ToolPath to CrmSvcUtil.exe.");
            return 1;
        }

        toolPath = resolvedToolPath;

        arguments.TryGetValue<string>(out var targetNamespace, "Namespace");
        targetNamespace ??= profile.Namespace ?? environment.EarlyBoundNamespace;
        targetNamespace = !string.IsNullOrWhiteSpace(targetNamespace)
            ? targetNamespace
            : environment.EarlyBoundNamespace ?? "DataverseTools.EarlyBound";

        arguments.TryGetValue<string>(out var serviceContextName, "ServiceContextName");
        serviceContextName ??= profile.ServiceContextName ?? "DataverseContext";

        arguments.TryGetValue<string>(out var entityNamesFilter, "EntityNamesFilter");
        entityNamesFilter ??= profile.EntityNamesFilter;

        var generateGlobalOptionSets = arguments.TryGetValue<bool>(out var generateGlobalOptionSetsValue, "GenerateGlobalOptionSets")
            ? generateGlobalOptionSetsValue
            : profile.GenerateGlobalOptionSets;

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
            WorkingDirectory = System.Environment.CurrentDirectory
        };

        try
        {
            using var process = Process.Start(processStartInfo);
            if (process is null)
            {
                await context.Output.WriteLineAsync("Unable to start CrmSvcUtil process.");
                return 1;
            }

            var standardOutput = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var standardError = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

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
            context.Configuration.EarlyBoundToolPath = toolPath;
            profile.ToolPath = null;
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

    private static string? ResolveCrmSvcUtilPath(string? candidatePath)
    {
        if (!string.IsNullOrWhiteSpace(candidatePath))
        {
            if (File.Exists(candidatePath))
            {
                return Path.GetFullPath(candidatePath);
            }

            var fullPath = Path.GetFullPath(candidatePath, System.Environment.CurrentDirectory);
            if (File.Exists(fullPath))
            {
                return fullPath;
            }

            return null;
        }

        var envPath = System.Environment.GetEnvironmentVariable("CRM_SVC_UTIL_PATH");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return envPath;
        }

        var commonCandidates = new List<string>
        {
            Path.Combine(System.Environment.CurrentDirectory, "CrmSvcUtil.exe"),
            Path.Combine(System.Environment.CurrentDirectory, "tools", "CrmSvcUtil.exe"),
            Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFilesX86), "Microsoft SDKs", "Dynamics 365", "Tools", "CrmSvcUtil.exe"),
            Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.ProgramFiles), "Microsoft SDKs", "Dynamics 365", "Tools", "CrmSvcUtil.exe")
        };

        foreach (var path in commonCandidates.Where(path => !string.IsNullOrWhiteSpace(path)))
        {
            if (File.Exists(path))
            {
                return path;
            }
        }

        var nugetPackageRoot = System.Environment.GetEnvironmentVariable("NUGET_PACKAGES");
        if (string.IsNullOrWhiteSpace(nugetPackageRoot))
        {
            nugetPackageRoot = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        }

        var coreToolsRoot = Path.Combine(nugetPackageRoot, "microsoft.crmsdk.coretools");
        if (Directory.Exists(coreToolsRoot))
        {
            var versionDirectories = Directory.EnumerateDirectories(coreToolsRoot)
                .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var versionDirectory in versionDirectories)
            {
                var nugetCandidates =
                    new[]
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

    private static string ResolveConnectionString(EnvironmentDefinition environment)
    {
        if (string.IsNullOrWhiteSpace(environment.ConnectionString))
        {
            return string.Empty;
        }

        return DataverseConnectionStringNormalizer.Normalize(environment.ConnectionString);
    }

    private static string Quote(string value)
    {
        return $"\"{value.Replace("\"", "\\\"")}\"";
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context,
        string argumentName,
        IReadOnlyDictionary<string, string> assignedArguments,
        string? prefix)
    {
        _ = assignedArguments;
        _ = prefix;

        if (!argumentName.Equals("ToolPath", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(context.Configuration.EarlyBoundToolPath))
        {
            return [];
        }

        return [context.Configuration.EarlyBoundToolPath];
    }
}
