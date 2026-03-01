using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Templates;

internal static class HtmlTemplateRenderer
{
    private const string SharedStylesFileName = "SharedStyles.css";
    private const string SharedScriptsFileName = "SharedScripts.js";
    private const string TemplateJsHelpersFileName = "TemplateJsHelpers.js";
    
    private static readonly ConcurrentDictionary<string, Lazy<string>> ResourceCache = new(StringComparer.Ordinal);
    private static readonly Lazy<IReadOnlyDictionary<string, string>> ResourceNameMap = new(() => BuildResourceNameMap(), LazyThreadSafetyMode.ExecutionAndPublication);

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
        // Try to find the resource by filename using our pre-built map
        if (!ResourceNameMap.Value.TryGetValue(fileName, out var resourceName))
        {
            throw new InvalidOperationException($"Embedded template resource for file '{fileName}' was not found. Available resources: {string.Join(", ", ResourceNameMap.Value.Keys)}");
        }

        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName);
        if (stream is null)
        {
            throw new InvalidOperationException($"Embedded template resource '{resourceName}' was not found in assembly.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Builds a map of filenames to their full embedded resource names by scanning the assembly.
    /// This eliminates the need to hard-code resource paths.
    /// </summary>
    private static IReadOnlyDictionary<string, string> BuildResourceNameMap()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var resourceNames = assembly.GetManifestResourceNames();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var resourceName in resourceNames)
        {
            // Extract the filename from the resource name (e.g., "DataverseTools.Core.Templates.js.SharedScripts.js" -> "SharedScripts.js")
            var lastDotIndex = resourceName.LastIndexOf('.');
            if (lastDotIndex > 0)
            {
                var beforeLastDot = resourceName[..lastDotIndex];
                var lastSegment = resourceName[(lastDotIndex + 1)..];
                
                // Check if this looks like a file with extension (e.g., "SharedScripts.js")
                var secondLastDotIndex = beforeLastDot.LastIndexOf('.');
                if (secondLastDotIndex > 0)
                {
                    var potentialExtension = beforeLastDot[(secondLastDotIndex + 1)..];
                    var fileName = $"{potentialExtension}.{lastSegment}";
                    
                    // Only add if it looks like a template file (html, css, or js)
                    if (fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith(".css", StringComparison.OrdinalIgnoreCase) ||
                        fileName.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
                    {
                        map[fileName] = resourceName;
                    }
                }
            }
        }

        return map;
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
