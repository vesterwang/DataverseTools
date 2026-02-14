using System.Text.Json;

namespace DataverseTools.Core.Configuration;

public sealed class JsonConfigurationStore(string configPath) : IConfigurationStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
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
        await JsonSerializer.SerializeAsync(stream, configuration, SerializerOptions, cancellationToken);
    }
}
