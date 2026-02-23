using System.Text.Json;
using System.Text.Json.Serialization;

namespace DataverseTools.Core.Configuration;

public sealed class JsonConfigurationStore(string configPath) : IConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
        WriteIndented = true
    };

    public async Task<ToolsConfiguration> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(configPath))
        {
            var defaultConfig = new ToolsConfiguration();
            await SaveAsync(defaultConfig, cancellationToken);
            return defaultConfig;
        }

        await using var stream = File.OpenRead(configPath);
        var configuration = await JsonSerializer.DeserializeAsync<ToolsConfiguration>(stream, SerializerOptions, cancellationToken);
        return configuration ?? new ToolsConfiguration();
    }

    public async Task SaveAsync(ToolsConfiguration configuration, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(configPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var stream = File.Create(configPath);
        var serializableConfiguration = new
        {
            Environments = configuration.Environments,
            DisabledCommands = configuration.DisabledCommands.Count > 0 ? configuration.DisabledCommands : null,
            ScheduledTasks = configuration.ScheduledTasks.Count > 0 ? configuration.ScheduledTasks : null,
            configuration.EarlyBoundToolPath,
            configuration.ActiveEnvironmentName
        };

        await JsonSerializer.SerializeAsync(stream, serializableConfiguration, SerializerOptions, cancellationToken);
    }
}
