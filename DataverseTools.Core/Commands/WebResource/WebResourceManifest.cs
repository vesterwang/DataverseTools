using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DataverseTools.Core.Commands.WebResource;

public sealed class WebResourceManifest
{
    public List<WebResourceManifestEntry> Resources { get; set; } = [];
}

public sealed class WebResourceManifestEntry
{
    public string Name { get; set; } = string.Empty;
    public string File { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
}

public static class WebResourceManifestStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static WebResourceManifest Load(string manifestPath)
    {
        using var stream = File.OpenRead(manifestPath);
        var manifest = JsonSerializer.Deserialize<WebResourceManifest>(stream, JsonOptions);
        return manifest ?? throw new InvalidOperationException("Manifest file is empty or invalid.");
    }

    public static void Save(string manifestPath, WebResourceManifest manifest)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(manifestPath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        using var stream = File.Create(manifestPath);
        JsonSerializer.Serialize(stream, manifest, JsonOptions);
    }

    public static string NormalizeRelativePath(string path)
    {
        return path.Replace('\\', '/');
    }

}

public static class WebResourceManifestGenerator
{
    private static readonly Regex GuidLikeTokenRegex = new(
        @"(?i)\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?|[0-9a-f]{32}",
        RegexOptions.Compiled);

    public static string Generate(
        string unpackFolder,
        string solutionName,
        string environmentName,
        DateTimeOffset generatedAtUtc)
    {
        var manifestPath = Path.Combine(unpackFolder, "webresources.manifest.json");
        var manifest = Create(unpackFolder, solutionName, environmentName, generatedAtUtc);
        WebResourceManifestStore.Save(manifestPath, manifest);
        return manifestPath;
    }

    public static WebResourceManifest Create(
        string unpackFolder,
        string solutionName,
        string environmentName,
        DateTimeOffset generatedAtUtc)
    {
        var manifest = new WebResourceManifest();

        var customizationsPath = Path.Combine(unpackFolder, "customizations.xml");
        var webResourcesFolder = Path.Combine(unpackFolder, "WebResources");
        if (!File.Exists(customizationsPath))
        {
            return manifest;
        }

        var document = XDocument.Load(customizationsPath);
        var webResources = document.Root?
            .Elements()
            .FirstOrDefault(element => element.Name.LocalName.Equals("WebResources", StringComparison.OrdinalIgnoreCase))
            ?.Elements()
            .ToArray() ?? [];

        foreach (var webResource in webResources)
        {
            var name = GetElementValue(webResource, "Name");
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var typeCode = int.TryParse(GetElementValue(webResource, "WebResourceType"), out var parsedType)
                ? parsedType
                : 0;
            var filePath = ResolveLocalFile(unpackFolder, webResourcesFolder, webResource, typeCode);
            var relativeFile = WebResourceManifestStore.NormalizeRelativePath(Path.GetRelativePath(unpackFolder, filePath));
            var entry = new WebResourceManifestEntry
            {
                Name = name,
                File = relativeFile,
                DisplayName = ResolveDisplayName(webResource, name)
            };

            manifest.Resources.Add(entry);
        }

        manifest.Resources = manifest.Resources
            .OrderBy(resource => resource.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return manifest;
    }

    private static string ResolveLocalFile(string unpackFolder, string webResourcesFolder, XElement webResource, int typeCode)
    {
        var extension = ResolveExtension(typeCode);
        foreach (var candidate in ResolveCandidates(webResource))
        {
            var exact = Path.Combine(webResourcesFolder, candidate);
            if (File.Exists(exact))
            {
                return exact;
            }

            if (!string.IsNullOrWhiteSpace(extension))
            {
                var withExtension = Path.Combine(webResourcesFolder, $"{Path.GetFileNameWithoutExtension(candidate)}{extension}");
                if (File.Exists(withExtension))
                {
                    return withExtension;
                }
            }
        }

        var fallbackName = MakeSafeFileName(GetElementValue(webResource, "Name"));
        if (!string.IsNullOrWhiteSpace(extension) && !Path.HasExtension(fallbackName))
        {
            fallbackName += extension;
        }

        return Path.Combine(webResourcesFolder, fallbackName);
    }

    private static IEnumerable<string> ResolveCandidates(XElement webResource)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var fileName = GetElementValue(webResource, "FileName");
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var normalizedFileName = NormalizeArtifactName(Path.GetFileName(fileName), isDirectory: false);
            candidates.Add(MakeSafeFileName(Path.GetFileName(fileName)));
            candidates.Add(normalizedFileName);
            candidates.Add(Path.GetFileNameWithoutExtension(MakeSafeFileName(Path.GetFileName(fileName))));
            candidates.Add(Path.GetFileNameWithoutExtension(normalizedFileName));
        }

        var name = GetElementValue(webResource, "Name");
        if (!string.IsNullOrWhiteSpace(name))
        {
            candidates.Add(MakeSafeFileName(name));
            candidates.Add(MakeSafeFileName(name.Replace(".", string.Empty)));
            candidates.Add(MakeSafeFileName(Path.GetFileNameWithoutExtension(name)));
        }

        return candidates.Where(candidate => !string.IsNullOrWhiteSpace(candidate));
    }

    private static string ResolveDisplayName(XElement webResource, string fallback)
    {
        var displayName = GetElementValue(webResource, "DisplayName");
        if (!string.IsNullOrWhiteSpace(displayName))
        {
            return displayName;
        }

        return fallback;
    }

    private static string GetElementValue(XElement element, string name)
    {
        return element.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
    }

    private static string? ResolveExtension(int typeCode)
    {
        return typeCode switch
        {
            1 => ".html",
            2 => ".css",
            3 => ".js",
            4 => ".xml",
            5 => ".png",
            6 => ".jpg",
            7 => ".gif",
            8 => ".xap",
            9 => ".xsl",
            10 => ".ico",
            11 => ".svg",
            12 => ".resx",
            _ => null
        };
    }

    private static string MakeSafeFileName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "webresource";
        }

        var invalid = Path.GetInvalidFileNameChars();
        var chars = value.Select(ch => invalid.Contains(ch) || ch is '/' or '\\' ? '_' : ch).ToArray();
        var safe = new string(chars).Trim('_', ' ');
        return string.IsNullOrWhiteSpace(safe) ? "webresource" : safe;
    }

    private static string NormalizeArtifactName(string name, bool isDirectory)
    {
        var stem = isDirectory ? name : Path.GetFileNameWithoutExtension(name);
        var extension = isDirectory ? string.Empty : Path.GetExtension(name);

        stem = GuidLikeTokenRegex.Replace(stem, string.Empty);
        stem = Regex.Replace(stem, @"[!]+", "-");
        stem = Regex.Replace(stem, @"[-_ ]{2,}", "-");
        stem = stem.Trim('-', '_', ' ');
        if (string.IsNullOrWhiteSpace(stem))
        {
            stem = "item";
        }

        return isDirectory ? stem : $"{stem}{extension}";
    }
}
