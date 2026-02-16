using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class UpdateOrganizationSettingCommand : IToolCommand
{
    private readonly IOrganizationSettingsOperations operations;

    public UpdateOrganizationSettingCommand()
        : this(new DataverseOrganizationSettingsOperations())
    {
    }

    public UpdateOrganizationSettingCommand(IOrganizationSettingsOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "Update-OrganizationSetting";
    public string Description => "Updates an OrgDBOrgSettings entry on the active environment organization record.";
    public string Usage => "Usage: Update-OrganizationSetting -Name <settingName> -Value <settingValue>";

    [CommandArgument("Name", Aliases = new[] { "Key" }, Required = true)]
    [CommandArgument("Value", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var settingName, "Name", "Key");
        arguments.TryGetValue<string>(out var settingValue, "Value");

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var updated = await operations.UpsertSettingAsync(connection, settingName, settingValue, cancellationToken);

        await context.Output.WriteLineAsync($"Updated setting: {updated.Name} = {updated.Value}");
        return 0;
    }
}
