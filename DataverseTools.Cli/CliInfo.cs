using System.Reflection;

namespace DataverseTools.Cli;

public static class CliInfo
{
    public static string GetVersion()
    {
        var assembly = typeof(CliInfo).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational;
        }

        var version = assembly.GetName().Version;
        return version?.ToString() ?? "0.0.0";
    }

    public static string GetHelpText()
    {
        return """
            DataverseTools CLI - PowerShell-style commands for Dataverse admins.

            Usage:
              dataverse-tools [--help] [--version]
              dataverse-tools <Command> [<args>]

            Common commands:
              List-Command
              Get-Help -Name <Verb-Noun>
              Use-Environment -Name <env>
              Connect-Environment

            Examples:
              dataverse-tools
              dataverse-tools List-Command
              dataverse-tools Get-Help -Name Export-SolutionWorkspace
              dataverse-tools Use-Environment -Name dev
            """;
    }
}
