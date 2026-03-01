using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Templates;

internal static class HtmlTemplateRenderer
{
    private const string ResourcePrefix = "DataverseTools.Core.Commands.Templates.";
    private const string SharedStylesFileName = "SharedStyles.css";
    private const string SharedScriptsFileName = "SharedScripts.js";
    private const string TemplateJsHelpersFileName = "TemplateJsHelpers.js";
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
        var script = GetResourceText(SharedScriptsFileName);
        var versionLiteral = JsonSerializer.Serialize(GetInformationalVersion());
        return script.Replace("__DVT_VERSION_JSON__", versionLiteral, StringComparison.Ordinal);
    }

    public static string GetTemplateJsHelpers()
    {
        return GetResourceText(TemplateJsHelpersFileName);
    }

    public static bool TryGetTemplateAsset(string requestPath, out string contentType, out string content)
    {
        contentType = string.Empty;
        content = string.Empty;

        if (string.IsNullOrWhiteSpace(requestPath))
        {
            return false;
        }

        var fileName = requestPath.Trim().TrimStart('/');
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName.Contains('/', StringComparison.Ordinal)
            || fileName.Contains('\\', StringComparison.Ordinal))
        {
            return false;
        }

        var extension = Path.GetExtension(fileName);
        if (extension.Equals(".css", StringComparison.OrdinalIgnoreCase))
        {
            contentType = "text/css; charset=utf-8";
        }
        else if (extension.Equals(".js", StringComparison.OrdinalIgnoreCase))
        {
            contentType = "application/javascript; charset=utf-8";
        }
        else
        {
            return false;
        }

        try
        {
            content = fileName.Equals(SharedScriptsFileName, StringComparison.OrdinalIgnoreCase)
                ? GetSharedScripts()
                : GetResourceText(fileName);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    public static void WriteSharedAssets(string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        File.WriteAllText(Path.Combine(outputDirectory, SharedStylesFileName), GetSharedStyles());
        File.WriteAllText(Path.Combine(outputDirectory, SharedScriptsFileName), GetSharedScripts());
        File.WriteAllText(Path.Combine(outputDirectory, TemplateJsHelpersFileName), GetTemplateJsHelpers());
    }

    public static void WriteAssets(string outputDirectory, params string[] fileNames)
    {
        Directory.CreateDirectory(outputDirectory);
        foreach (var fileName in fileNames.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var content = fileName.Equals(SharedScriptsFileName, StringComparison.OrdinalIgnoreCase)
                ? GetSharedScripts()
                : GetResourceText(fileName);
            File.WriteAllText(Path.Combine(outputDirectory, fileName), content);
        }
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

    private static string GetInformationalVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            return informational;
        }

        return assembly.GetName().Version?.ToString() ?? "0.0.0";
    }
}
