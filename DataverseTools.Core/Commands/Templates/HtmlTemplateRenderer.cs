using System.Collections.Concurrent;
using System.Reflection;

namespace DataverseTools.Core.Commands.Templates;

internal static class HtmlTemplateRenderer
{
    private const string ResourcePrefix = "DataverseTools.Core.Commands.Templates.";
    private const string SharedStylesFileName = "SharedStyles.css";
    private const string SharedScriptsFileName = "SharedScripts.js";
    private static readonly ConcurrentDictionary<string, Lazy<string>> ResourceCache = new(StringComparer.Ordinal);

    public static string Render(string templateFileName)
    {
        return GetResourceText(templateFileName);
    }

    public static string GetSharedStyles()
    {
        return GetResourceText(SharedStylesFileName);
    }

    public static string GetSharedScripts()
    {
        return GetResourceText(SharedScriptsFileName);
    }

    public static void WriteSharedAssets(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        File.WriteAllText(Path.Combine(outputDirectory, SharedStylesFileName), GetSharedStyles());
        File.WriteAllText(Path.Combine(outputDirectory, SharedScriptsFileName), GetSharedScripts());
    }

    private static string GetResourceText(string fileName)
    {
        return ResourceCache.GetOrAdd(fileName, key => new Lazy<string>(() => LoadResourceText(key), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
    }

    private static string LoadResourceText(string fileName)
    {
        var resourceName = $"{ResourcePrefix}{fileName}";
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Embedded template resource '{resourceName}' was not found.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
