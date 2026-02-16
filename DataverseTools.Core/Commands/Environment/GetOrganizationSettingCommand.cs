using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class GetOrganizationSettingCommand : IToolCommand
{
    private readonly IOrganizationSettingsOperations operations;

    public GetOrganizationSettingCommand()
        : this(new DataverseOrganizationSettingsOperations())
    {
    }

    public GetOrganizationSettingCommand(IOrganizationSettingsOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Get-OrganizationSetting";
    public string Description => "Gets one OrgDBOrgSettings entry by key from the active environment organization record.";
    public string Usage => "Usage: Get-OrganizationSetting -Name <settingName>";

    [CommandArgument("Name", Aliases = new[] { "Key" }, Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var settingName, "Name", "Key");

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var setting = await operations.GetSettingAsync(connection, settingName, cancellationToken);
        if (setting is null)
        {
            await context.Output.WriteLineAsync($"Setting '{settingName}' not found.");
            return 1;
        }

        await context.Output.WriteLineAsync($"{setting.Name} = {setting.Value}");
        return 0;
    }
}
