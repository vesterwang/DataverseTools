using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.WebResource;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.Xrm.Sdk.Query;
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace DataverseTools.Core.Commands.Solution;

public sealed class ExportSolutionWorkspaceCommand : IToolCommand
{
    private static readonly Regex GuidLikeTokenRegex = new(
        @"(?i)\{?[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}\}?|[0-9a-f]{32}",
        RegexOptions.Compiled);

    private readonly ISolutionCommandOperations operations;
    private readonly IFileLauncher fileLauncher;
    private readonly SolutionComponentIndexWriter componentIndexWriter;

    public interface IFileLauncher
    {
        void Open(string path);
    }

    private sealed class DefaultFileLauncher : IFileLauncher
    {
        public void Open(string path)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
    }

    public ExportSolutionWorkspaceCommand()
        : this(new DataverseSolutionCommandOperations(), new DefaultFileLauncher())
    {
    }

    public ExportSolutionWorkspaceCommand(ISolutionCommandOperations operations, IFileLauncher? fileLauncher = null)
    {
        this.operations = operations;
        this.fileLauncher = fileLauncher ?? new DefaultFileLauncher();
        componentIndexWriter = new SolutionComponentIndexWriter();
    }

    public string Name => "Export-SolutionWorkspace";
    public string Description => "Backs up a solution from the active environment, exporting both package types for unmanaged solutions.";
    public string Usage => "Usage: Export-SolutionWorkspace -Solution <name> [-ZipOutputFolder <folder>] [-UnpackOutputFolder <folder> [-OverwriteUnpackedFiles]]";

    [CommandArgument("Solution", Required = true)]
    [CommandArgument("ZipOutputFolder", RequiresExplicitValue = true)]
    [CommandArgument("UnpackOutputFolder", RequiresExplicitValue = true)]
    [CommandArgument("OverwriteUnpackedFiles", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        arguments.TryGetValue<string>(out var solutionName, "Solution");
        var activeEnvironment = context.GetRequiredActiveEnvironment();

        var currentDirectory = Directory.GetCurrentDirectory();
        var solutionsFolder = Path.Combine(currentDirectory, "solutions");
        var environmentFolder = Path.Combine(solutionsFolder, activeEnvironment.Name);
        var hasCustomUnpackFolder = arguments.TryGetValue<string>(out var unpackOutputFolder, "UnpackOutputFolder");
        var overwriteUnpackedFiles = arguments.TryGetValue<bool>(out var overwrite, "OverwriteUnpackedFiles") && overwrite;
        if (overwriteUnpackedFiles && !hasCustomUnpackFolder)
        {
            await context.Output.WriteLineAsync("-OverwriteUnpackedFiles requires -UnpackOutputFolder.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        string zipFolder;
        string unpackFolder;
        try
        {
            zipFolder = arguments.TryGetValue<string>(out var zipOutputFolder, "ZipOutputFolder")
                ? Path.GetFullPath(zipOutputFolder, currentDirectory)
                : environmentFolder;
            unpackFolder = hasCustomUnpackFolder
                ? Path.GetFullPath(unpackOutputFolder, currentDirectory)
                : Path.Combine(environmentFolder, solutionName);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            await context.Output.WriteLineAsync($"Invalid output folder: {exception.Message}");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var relativeZipFolder = Path.GetRelativePath(unpackFolder, zipFolder);
        if (!Path.IsPathRooted(relativeZipFolder)
            && relativeZipFolder != ".."
            && !relativeZipFolder.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
        {
            await context.Output.WriteLineAsync("The ZIP output folder cannot be the unpack folder or a subfolder of it.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (hasCustomUnpackFolder && File.Exists(unpackFolder))
        {
            await context.Output.WriteLineAsync($"Unpack output path is a file: {unpackFolder}");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (hasCustomUnpackFolder && !overwriteUnpackedFiles
            && Directory.Exists(unpackFolder) && Directory.EnumerateFileSystemEntries(unpackFolder).Any())
        {
            await context.Output.WriteLineAsync($"Unpack output folder must be new or empty: {unpackFolder}");
            await context.Output.WriteLineAsync("Use -OverwriteUnpackedFiles to replace matching export files without deleting other files.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var solution = await operations.GetSolutionAsync(connection, solutionName, cancellationToken);
        if (solution is null)
        {
            await context.Output.WriteLineAsync($"Solution '{solutionName}' not found.");
            return 1;
        }

        var exportManaged = solution.IsManaged;
        var package = await operations.ExportSolutionAsync(connection, solutionName, exportManaged, cancellationToken);
        var exportedAt = DateTimeOffset.UtcNow;
        Directory.CreateDirectory(zipFolder);
        var jsConfigPath = hasCustomUnpackFolder ? null : EnsureSolutionsJsConfig(solutionsFolder);

        var versionToken = SanitizeVersionToken(solution.Version);
        var managedToken = exportManaged ? "managed" : "unmanaged";
        var zipPath = Path.Combine(zipFolder, $"{solutionName}_{versionToken}_{managedToken}.zip");
        await File.WriteAllBytesAsync(zipPath, package, cancellationToken);
        await context.Output.WriteLineAsync($"Solution backup created: {zipPath}");

        if (!exportManaged)
        {
            var managedPackage = await operations.ExportSolutionAsync(connection, solutionName, managed: true, cancellationToken);
            var managedZipPath = Path.Combine(zipFolder, $"{solutionName}_{versionToken}_managed.zip");
            await File.WriteAllBytesAsync(managedZipPath, managedPackage, cancellationToken);
            await context.Output.WriteLineAsync($"Solution backup created: {managedZipPath}");
        }

        if (!hasCustomUnpackFolder && Directory.Exists(unpackFolder))
        {
            Directory.Delete(unpackFolder, recursive: true);
        }

        var activeEnvironmentUrl = activeEnvironment.GetUrl();
        var environmentId = TryResolveEnvironmentId(activeEnvironmentUrl, connection);
        var summary = new SolutionIndexSummary(
            activeEnvironment.Name,
            activeEnvironmentUrl ?? string.Empty,
            solution.UniqueName,
            solution.FriendlyName,
            solution.Version,
            solution.SolutionId,
            solution.IsManaged,
            solution.IsVisible,
            solution.ModifiedOn,
            exportedAt);
        var (workspaceJsConfigPath, indexPath, webResourceManifestPath, componentCount) = WriteWorkspace(
            zipPath, unpackFolder, jsConfigPath, !hasCustomUnpackFolder, overwriteUnpackedFiles, environmentId, summary, cancellationToken);

        await context.Output.WriteLineAsync($"Solution unpacked: {unpackFolder}");
        await context.Output.WriteLineAsync($"JS config available: {workspaceJsConfigPath}");
        await context.Output.WriteLineAsync($"Web resource manifest generated: {webResourceManifestPath}");
        await context.Output.WriteLineAsync($"Customization components generated: {componentCount}");
        await context.Output.WriteLineAsync($"Component index generated: {indexPath}");
        try
        {
            fileLauncher.Open(indexPath);
            await context.Output.WriteLineAsync("Component index opened in default browser.");
        }
        catch (Exception exception)
        {
            await context.Output.WriteLineAsync($"Unable to open component index automatically: {exception.Message}");
        }

        return 0;
    }

    private (string JsConfigPath, string IndexPath, string ManifestPath, int ComponentCount) WriteWorkspace(
        string zipPath,
        string unpackFolder,
        string? jsConfigPath,
        bool overwriteZipEntries,
        bool overwriteUnpackedFiles,
        string? environmentId,
        SolutionIndexSummary summary,
        CancellationToken cancellationToken)
    {
        var destination = new DirectoryInfo(unpackFolder);
        DirectoryInfo? stagingFolder = null;
        if (overwriteUnpackedFiles)
        {
            RejectReparsePoint(destination);
            destination.Create();
            stagingFolder = destination.CreateSubdirectory($".dvt-export-{Guid.NewGuid():N}");
        }

        try
        {
            // Normalize only the new export, not unrelated files already in the destination.
            var workspace = stagingFolder?.FullName ?? unpackFolder;
            ZipFile.ExtractToDirectory(zipPath, workspace, overwriteFiles: overwriteZipEntries);
            NormalizeArtifactNames(workspace);
            ApplyWebResourceExtensions(workspace);
            jsConfigPath ??= EnsureSolutionsJsConfig(workspace);
            var componentEntries = SplitCustomizationsByType(workspace, environmentId, summary.SolutionId);
            var indexPath = componentIndexWriter.Write(workspace, componentEntries, summary);
            var manifestPath = WebResourceManifestGenerator.Generate(workspace, summary.SolutionUniqueName, summary.EnvironmentName, summary.ExportedAt);

            if (stagingFolder is null)
            {
                return (jsConfigPath, indexPath, manifestPath, componentEntries.Count);
            }

            var destinationJsConfig = Path.Combine(unpackFolder, Path.GetFileName(jsConfigPath));
            MergeWorkspace(stagingFolder, destination, destinationJsConfig, cancellationToken);
            return (
                destinationJsConfig,
                Path.Combine(unpackFolder, Path.GetFileName(indexPath)),
                Path.Combine(unpackFolder, Path.GetFileName(manifestPath)),
                componentEntries.Count);
        }
        finally
        {
            stagingFolder?.Delete(recursive: true);
        }
    }

    private static void MergeWorkspace(
        DirectoryInfo source, DirectoryInfo destination, string destinationJsConfig, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        RejectReparsePoint(destination);
        destination.Create();

        foreach (var file in source.GetFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var target = new FileInfo(Path.Combine(destination.FullName, file.Name));
            if (string.Equals(target.FullName, destinationJsConfig, StringComparison.OrdinalIgnoreCase) && target.Exists)
            {
                continue;
            }

            RejectReparsePoint(target);
            file.MoveTo(target.FullName, overwrite: true);
        }

        foreach (var directory in source.EnumerateDirectories())
        {
            MergeWorkspace(directory, new DirectoryInfo(Path.Combine(destination.FullName, directory.Name)), destinationJsConfig, cancellationToken);
        }
    }

    private static void RejectReparsePoint(FileSystemInfo path)
    {
        var attributes = path.Attributes;
        if (attributes != (FileAttributes)(-1) && (attributes & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException($"Cannot overwrite unpacked files through a symbolic link or junction: {path.FullName}");
        }
    }

    private static string EnsureSolutionsJsConfig(string solutionsFolder)
    {
        Directory.CreateDirectory(solutionsFolder);

        var jsConfigPath = Path.Combine(solutionsFolder, "jsconfig.json");
        if (File.Exists(jsConfigPath))
        {
            return jsConfigPath;
        }

        const string jsConfig = """
        {
          "compilerOptions": {
            "checkJs": true,
            "target": "ES2020",
            "types": [
              "xrm"
            ]
          },
          "include": [
            "**/*.js"
          ],
          "exclude": [
            "node_modules",
            "bin",
            "obj"
          ]
        }
        """;

        File.WriteAllText(jsConfigPath, jsConfig);
        return jsConfigPath;
    }

    private static string SanitizeVersionToken(string version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return "0_0_0_0";
        }

        var token = version.Replace('.', '_');
        token = Regex.Replace(token, @"[^0-9_]", string.Empty);
        return string.IsNullOrWhiteSpace(token) ? "0_0_0_0" : token;
    }

    private static IReadOnlyList<SolutionComponentIndexEntry> SplitCustomizationsByType(string unpackFolder, string? environmentId, Guid solutionId)
    {
        var customizationsPath = Path.Combine(unpackFolder, "customizations.xml");
        if (!File.Exists(customizationsPath))
        {
            return [];
        }

        var document = XDocument.Load(customizationsPath);
        var root = document.Root;
        if (root is null)
        {
            return [];
        }

        var componentsRoot = Path.Combine(unpackFolder, "components");
        Directory.CreateDirectory(componentsRoot);

        var entries = new List<SolutionComponentIndexEntry>();
        foreach (var section in root.Elements())
        {
            var componentType = section.Name.LocalName;
            var sectionComponents = section.Elements().ToArray();
            if (sectionComponents.Length == 0)
            {
                continue;
            }

            var sectionFolder = Path.Combine(componentsRoot, MakeSafeFileName(section.Name.LocalName));
            Directory.CreateDirectory(sectionFolder);

            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < sectionComponents.Length; i++)
            {
                var component = sectionComponents[i];
                var componentName = ResolveComponentName(component, i + 1);
                componentName = EnsureUniqueName(componentName, usedNames);

                var outputPath = Path.Combine(sectionFolder, $"{componentName}.json");
                var objectModel = ConvertElementToObject(component);
                var json = JsonSerializer.Serialize(objectModel, new JsonSerializerOptions { WriteIndented = true });
                File.WriteAllText(outputPath, json);

                var relativePath = Path.GetRelativePath(unpackFolder, outputPath).Replace('\\', '/');
                var powerAppsUrl = BuildPowerAppsSolutionUrl(environmentId, solutionId);
                entries.Add(new SolutionComponentIndexEntry(componentType, componentName, relativePath, powerAppsUrl));
            }
        }

        return entries;
    }

    private static string EnsureUniqueName(string baseName, ISet<string> usedNames)
    {
        if (usedNames.Add(baseName))
        {
            return baseName;
        }

        var suffix = 2;
        while (!usedNames.Add($"{baseName}_{suffix}"))
        {
            suffix++;
        }

        return $"{baseName}_{suffix}";
    }

    private static string ResolveComponentName(XElement component, int index)
    {
        if (component.Name.LocalName.Equals("AppModuleSiteMap", StringComparison.OrdinalIgnoreCase))
        {
            var description = component
                .Descendants()
                .FirstOrDefault(element => element.Name.LocalName.Equals("LocalizedName", StringComparison.OrdinalIgnoreCase))
                ?.Attributes()
                .FirstOrDefault(attribute => attribute.Name.LocalName.Equals("description", StringComparison.OrdinalIgnoreCase))
                ?.Value;

            if (!string.IsNullOrWhiteSpace(description))
            {
                return MakeSafeFileName(description);
            }
        }

        var candidate = GetCandidateName(component);
        if (string.IsNullOrWhiteSpace(candidate))
        {
            candidate = $"{component.Name.LocalName}_{index}";
        }

        return MakeSafeFileName(candidate);
    }

    private static string? GetCandidateName(XElement component)
    {
        var attributeName = component.Attribute("name")?.Value ?? component.Attribute("Name")?.Value;
        if (!string.IsNullOrWhiteSpace(attributeName))
        {
            return attributeName;
        }

        var elementNames = new[]
        {
            "Name",
            "UniqueName",
            "SchemaName",
            "DisplayName",
            "LocalizedName",
            "LogicalName",
            "FileName",
            "RoleId",
            "WorkflowId",
            "Id"
        };

        foreach (var name in elementNames)
        {
            var value = component.Elements().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            value = component.Descendants().FirstOrDefault(e => e.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static object ConvertElementToObject(XElement element)
    {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

        foreach (var attribute in element.Attributes())
        {
            result[$"@{attribute.Name.LocalName}"] = attribute.Value;
        }

        var groupedChildren = element.Elements()
            .GroupBy(child => child.Name.LocalName, StringComparer.OrdinalIgnoreCase);

        foreach (var group in groupedChildren)
        {
            var children = group.Select(ConvertElementToObject).ToArray();
            result[group.Key] = children.Length == 1 ? children[0] : children;
        }

        var textNodes = element.Nodes().OfType<XText>().Select(node => node.Value.Trim()).Where(value => !string.IsNullOrWhiteSpace(value)).ToArray();
        if (textNodes.Length > 0)
        {
            result["#text"] = textNodes.Length == 1 ? textNodes[0] : string.Join(" ", textNodes);
        }

        if (result.Count == 0)
        {
            return element.Value;
        }

        return result;
    }

    private static void NormalizeArtifactNames(string rootFolder)
    {
        var files = Directory.GetFiles(rootFolder, "*", SearchOption.AllDirectories);
        foreach (var file in files)
        {
            RenameIfNeeded(file, isDirectory: false);
        }

        var directories = Directory.GetDirectories(rootFolder, "*", SearchOption.AllDirectories)
            .OrderByDescending(path => path.Length)
            .ToArray();
        foreach (var directory in directories)
        {
            RenameIfNeeded(directory, isDirectory: true);
        }
    }

    private static void RenameIfNeeded(string path, bool isDirectory)
    {
        var parent = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(parent))
        {
            return;
        }

        var oldName = Path.GetFileName(path);
        var newName = NormalizeArtifactName(oldName, isDirectory);
        if (string.Equals(oldName, newName, StringComparison.Ordinal))
        {
            return;
        }

        var destinationPath = Path.Combine(parent, newName);
        if (File.Exists(destinationPath) || Directory.Exists(destinationPath))
        {
            destinationPath = GetUniquePath(parent, newName, isDirectory);
        }

        if (isDirectory)
        {
            Directory.Move(path, destinationPath);
            return;
        }

        File.Move(path, destinationPath);
    }

    private static string GetUniquePath(string parent, string name, bool isDirectory)
    {
        var stem = isDirectory ? name : Path.GetFileNameWithoutExtension(name);
        var extension = isDirectory ? string.Empty : Path.GetExtension(name);
        var index = 2;
        string candidateName;
        string candidatePath;
        do
        {
            candidateName = $"{stem}_{index}{extension}";
            candidatePath = Path.Combine(parent, candidateName);
            index++;
        } while (File.Exists(candidatePath) || Directory.Exists(candidatePath));

        return candidatePath;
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

    private static void ApplyWebResourceExtensions(string unpackFolder)
    {
        var webResourcesFolder = Path.Combine(unpackFolder, "WebResources");
        var customizationsPath = Path.Combine(unpackFolder, "customizations.xml");
        if (!Directory.Exists(webResourcesFolder) || !File.Exists(customizationsPath))
        {
            return;
        }

        var document = XDocument.Load(customizationsPath);
        var root = document.Root;
        var webResources = root?
            .Elements()
            .FirstOrDefault(element => element.Name.LocalName.Equals("WebResources", StringComparison.OrdinalIgnoreCase))
            ?.Elements()
            .ToArray();
        if (webResources is null || webResources.Length == 0)
        {
            return;
        }

        var extensionMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var webResource in webResources)
        {
            var extension = ResolveWebResourceExtension(webResource);
            if (string.IsNullOrWhiteSpace(extension))
            {
                continue;
            }

            foreach (var candidate in ResolveWebResourceCandidates(webResource))
            {
                if (!extensionMap.ContainsKey(candidate))
                {
                    extensionMap[candidate] = extension;
                }
            }
        }

        foreach (var filePath in Directory.GetFiles(webResourcesFolder, "*", SearchOption.TopDirectoryOnly))
        {
            var fileName = Path.GetFileName(filePath);
            var currentExtension = Path.GetExtension(fileName);
            var stem = Path.GetFileNameWithoutExtension(fileName);
            if (!extensionMap.TryGetValue(stem, out var expectedExtension))
            {
                continue;
            }

            if (string.Equals(currentExtension, expectedExtension, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var targetName = $"{stem}{expectedExtension}";
            var targetPath = Path.Combine(webResourcesFolder, targetName);
            if (File.Exists(targetPath))
            {
                targetPath = GetUniquePath(webResourcesFolder, targetName, isDirectory: false);
            }

            File.Move(filePath, targetPath);
        }
    }

    private static IEnumerable<string> ResolveWebResourceCandidates(XElement webResource)
    {
        var candidates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var fileName = webResource.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("FileName", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!string.IsNullOrWhiteSpace(fileName))
        {
            var fromFileName = NormalizeArtifactName(Path.GetFileName(fileName), isDirectory: false);
            candidates.Add(Path.GetFileNameWithoutExtension(fromFileName));
        }

        var name = webResource.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("Name", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!string.IsNullOrWhiteSpace(name))
        {
            var fromName = MakeSafeFileName(name);
            candidates.Add(fromName);

            var withoutDots = MakeSafeFileName(name.Replace(".", string.Empty));
            candidates.Add(withoutDots);

            var nameWithoutExtension = MakeSafeFileName(Path.GetFileNameWithoutExtension(name));
            candidates.Add(nameWithoutExtension);
        }

        return candidates.Where(candidate => !string.IsNullOrWhiteSpace(candidate));
    }

    private static string? ResolveWebResourceExtension(XElement webResource)
    {
        var typeText = webResource.Elements().FirstOrDefault(e => e.Name.LocalName.Equals("WebResourceType", StringComparison.OrdinalIgnoreCase))?.Value;
        if (!int.TryParse(typeText, out var typeValue))
        {
            return null;
        }

        return typeValue switch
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

    private static string BuildPowerAppsSolutionUrl(string? environmentId, Guid solutionId)
    {
        if (string.IsNullOrWhiteSpace(environmentId))
        {
            return $"https://make.powerapps.com/solutions/{solutionId:D}";
        }

        return $"https://make.powerapps.com/environments/{Uri.EscapeDataString(environmentId)}/solutions/{solutionId:D}";
    }

    private static string? TryResolveEnvironmentId(string? activeEnvironmentUrl, object? connection)
    {
        try
        {
            var idFromUrl = TryParseEnvironmentIdFromUrl(activeEnvironmentUrl);
            if (!string.IsNullOrWhiteSpace(idFromUrl))
            {
                return idFromUrl;
            }

            if (connection is null)
            {
                return null;
            }

            if (connection is not Microsoft.PowerPlatform.Dataverse.Client.ServiceClient serviceClient)
            {
                return null;
            }

            var fromServiceClient = TryReadServiceClientEnvironmentId(serviceClient);
            if (!string.IsNullOrWhiteSpace(fromServiceClient))
            {
                return fromServiceClient;
            }

            var organizationQuery = new QueryExpression("organization")
            {
                ColumnSet = new ColumnSet("environmentid"),
                TopCount = 1
            };
            var organization = serviceClient.RetrieveMultiple(organizationQuery).Entities.FirstOrDefault();
            if (organization is not null)
            {
                if (organization.Attributes.TryGetValue("environmentid", out var environmentIdValue))
                {
                    if (environmentIdValue is Guid guidValue && guidValue != Guid.Empty)
                    {
                        return guidValue.ToString("D");
                    }

                    if (environmentIdValue is string textValue && !string.IsNullOrWhiteSpace(textValue))
                    {
                        return textValue.Trim();
                    }
                }
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string? TryParseEnvironmentIdFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return null;
        }

        var match = Regex.Match(url, @"(?i)/environments/([^/?#]+)");
        if (!match.Success)
        {
            return null;
        }

        return Uri.UnescapeDataString(match.Groups[1].Value);
    }

    private static string? TryReadServiceClientEnvironmentId(Microsoft.PowerPlatform.Dataverse.Client.ServiceClient serviceClient)
    {
        try
        {
            var property = serviceClient.GetType().GetProperty("EnvironmentId");
            if (property?.CanRead != true)
            {
                return null;
            }

            var value = property.GetValue(serviceClient);
            if (value is Guid guidValue && guidValue != Guid.Empty)
            {
                return guidValue.ToString("D");
            }

            if (value is string textValue && !string.IsNullOrWhiteSpace(textValue))
            {
                return textValue.Trim();
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static string MakeSafeFileName(string value)
    {
        var trimmed = value.Trim();
        trimmed = GuidLikeTokenRegex.Replace(trimmed, string.Empty);
        trimmed = Regex.Replace(trimmed, @"\s+", " ");
        trimmed = Regex.Replace(trimmed, "[/\\\\:<>|?*\"']", "-");
        trimmed = Regex.Replace(trimmed, @"[- ]{2,}", " ");
        trimmed = trimmed.Trim(' ', '.', '-', '_');
        return string.IsNullOrWhiteSpace(trimmed) ? "component" : trimmed;
    }

}
