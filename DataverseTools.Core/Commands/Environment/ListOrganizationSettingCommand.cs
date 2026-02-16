using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;

namespace DataverseTools.Core.Commands.Environment;

public sealed class ListOrganizationSettingCommand : IToolCommand
{
    private readonly IOrganizationSettingsOperations operations;

    public ListOrganizationSettingCommand()
        : this(new DataverseOrganizationSettingsOperations())
    {
    }

    public ListOrganizationSettingCommand(IOrganizationSettingsOperations operations)
    {
        this.operations = operations;
    }

    public string Name => "List-OrganizationSetting";
    public string Description => "Lists OrgDBOrgSettings entries from the active environment organization record.";
    public string Usage => "Usage: List-OrganizationSetting";

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var settings = await operations.ListSettingsAsync(connection, cancellationToken);
        if (settings.Count == 0)
        {
            await context.Output.WriteLineAsync("No organization settings found in OrgDBOrgSettings.");
            return 0;
        }

        await context.Output.WriteLineAsync($"Settings: {settings.Count}");
        await context.Output.WriteLineAsync();
        foreach (var setting in settings)
        {
            await context.Output.WriteLineAsync($"{setting.Name} = {setting.Value}");
        }

        return 0;
    }
}
