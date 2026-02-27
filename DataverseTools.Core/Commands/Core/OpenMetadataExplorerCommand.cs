using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenMetadataExplorerCommand : IToolCommand
{
    private readonly IMetadataExplorerUiRunner uiRunner;

    public interface IMetadataExplorerUiRunner
    {
        Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            string environmentName,
            string? environmentUrl,
            CancellationToken cancellationToken);
    }

    public interface IUrlLauncher
    {
        void Open(string url);
    }

    private sealed class DefaultUrlLauncher : IUrlLauncher
    {
        public void Open(string url)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
    }

    private sealed class BrowserMetadataExplorerUiRunner(IUrlLauncher launcher) : IMetadataExplorerUiRunner
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public async Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            string environmentName,
            string? environmentUrl,
            CancellationToken cancellationToken)
        {
            var metadataCache = new MetadataCache();
            var environmentId = TryResolveEnvironmentId(environmentUrl, connection);
            var port = GetAvailablePort();
            var baseUrl = $"http://127.0.0.1:{port}/";

            using var listener = new HttpListener();
            listener.Prefixes.Add(baseUrl);
            listener.Start();

            try
            {
                launcher.Open(baseUrl);
            }
            catch (Exception ex)
            {
                await output.WriteLineAsync($"Unable to open Metadata Explorer UI automatically: {ex.Message}");
                await output.WriteLineAsync($"Open this URL manually: {baseUrl}");
            }

            await output.WriteLineAsync($"Metadata Explorer UI opened: {baseUrl}");
            await output.WriteLineAsync("Close the browser tab or press Ctrl+C to stop the command.");

            var shouldStop = false;
            using var cancellationRegistration = cancellationToken.Register(() =>
            {
                try
                {
                    listener.Abort();
                }
                catch
                {
                }
            });

            while (!shouldStop && !cancellationToken.IsCancellationRequested)
            {
                var httpContext = await ReceiveContextAsync(listener, cancellationToken);
                if (httpContext is null)
                {
                    break;
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    break;
                }

                shouldStop = await HandleRequestAsync(
                    httpContext,
                    connection,
                    metadataCache,
                    environmentName,
                    environmentUrl,
                    environmentId,
                    cancellationToken);
            }

            return 0;
        }

        private static async Task<bool> HandleRequestAsync(
            HttpListenerContext context,
            ServiceClient connection,
            MetadataCache metadataCache,
            string environmentName,
            string? environmentUrl,
            string? environmentId,
            CancellationToken cancellationToken)
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/", StringComparison.OrdinalIgnoreCase))
            {
                var html = BuildHtml(environmentName, environmentUrl);
                await TryWriteTextAsync(context.Response, html, "text/html; charset=utf-8", HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/SharedStyles.css", StringComparison.OrdinalIgnoreCase))
            {
                await TryWriteTextAsync(context.Response, HtmlTemplateRenderer.GetSharedStyles(), "text/css; charset=utf-8", HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/SharedScripts.js", StringComparison.OrdinalIgnoreCase))
            {
                await TryWriteTextAsync(context.Response, HtmlTemplateRenderer.GetSharedScripts(), "application/javascript; charset=utf-8", HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/TemplateJsHelpers.js", StringComparison.OrdinalIgnoreCase))
            {
                await TryWriteTextAsync(context.Response, HtmlTemplateRenderer.GetTemplateJsHelpers(), "application/javascript; charset=utf-8", HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/solutions", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var solutions = await metadataCache.GetSolutionsAsync(connection, cancellationToken);
                    await TryWriteJsonAsync(context.Response, SolutionsResponse.Succeeded(solutions), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, SolutionsResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/metadata", StringComparison.OrdinalIgnoreCase))
            {
                var solutionUniqueName = context.Request.QueryString["solution"];
                if (string.IsNullOrWhiteSpace(solutionUniqueName))
                {
                    await TryWriteJsonAsync(context.Response, MetadataResponse.Failed("Query parameter 'solution' is required."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var metadata = await metadataCache.GetForSolutionAsync(connection, solutionUniqueName, environmentId, cancellationToken);
                    await TryWriteJsonAsync(context.Response, MetadataResponse.Succeeded(metadata.Tables), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, MetadataResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/shutdown", StringComparison.OrdinalIgnoreCase))
            {
                await TryWriteJsonAsync(context.Response, new { success = true }, HttpStatusCode.OK);
                return true;
            }

            await TryWriteTextAsync(context.Response, "Not found", "text/plain; charset=utf-8", HttpStatusCode.NotFound);
            return false;
        }

        private static async Task<HttpListenerContext?> ReceiveContextAsync(HttpListener listener, CancellationToken cancellationToken)
        {
            try
            {
                if (!listener.IsListening)
                {
                    return null;
                }

                var contextTask = listener.GetContextAsync();
                var completedTask = await Task.WhenAny(contextTask, Task.Delay(Timeout.Infinite, cancellationToken));
                if (completedTask != contextTask)
                {
                    return null;
                }

                return await contextTask;
            }
            catch (HttpListenerException) when (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
            catch (InvalidOperationException exception) when (cancellationToken.IsCancellationRequested && IsListenerShutdownException(exception))
            {
                return null;
            }
            catch (IOException) when (cancellationToken.IsCancellationRequested)
            {
                return null;
            }
        }

        private static bool IsListenerShutdownException(Exception exception)
        {
            if (exception is ObjectDisposedException)
            {
                return true;
            }

            if (exception.Message.Contains("ThreadPoolBoundHandle", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return exception.InnerException is not null && IsListenerShutdownException(exception.InnerException);
        }

        private static async Task WriteJsonAsync(HttpListenerResponse response, object payload, HttpStatusCode statusCode)
        {
            var json = JsonSerializer.Serialize(payload, JsonOptions);
            await WriteTextAsync(response, json, "application/json; charset=utf-8", statusCode);
        }

        private static async Task TryWriteJsonAsync(HttpListenerResponse response, object payload, HttpStatusCode statusCode)
        {
            try
            {
                await WriteJsonAsync(response, payload, statusCode);
            }
            catch (Exception exception) when (IsResponseWriteException(exception))
            {
            }
        }

        private static async Task WriteTextAsync(HttpListenerResponse response, string text, string contentType, HttpStatusCode statusCode)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            response.StatusCode = (int)statusCode;
            response.ContentType = contentType;
            response.ContentLength64 = bytes.Length;
            response.Headers["Cache-Control"] = "no-store";
            await response.OutputStream.WriteAsync(bytes);
            response.OutputStream.Close();
        }

        private static async Task TryWriteTextAsync(HttpListenerResponse response, string text, string contentType, HttpStatusCode statusCode)
        {
            try
            {
                await WriteTextAsync(response, text, contentType, statusCode);
            }
            catch (Exception exception) when (IsResponseWriteException(exception))
            {
            }
        }

        private static bool IsResponseWriteException(Exception exception)
        {
            if (exception is ObjectDisposedException or HttpListenerException or IOException)
            {
                return true;
            }

            if (exception is InvalidOperationException invalidOperationException
                && invalidOperationException.Message.Contains("response has been submitted", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return exception.InnerException is not null && IsResponseWriteException(exception.InnerException);
        }

        private static int GetAvailablePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static string BuildHtml(string environmentName, string? environmentUrl)
        {
            var encodedEnvironmentName = WebUtility.HtmlEncode(environmentName);
            var encodedEnvironmentUrl = WebUtility.HtmlEncode(environmentUrl ?? string.Empty);
            var environmentInfoHtml = string.IsNullOrWhiteSpace(environmentUrl)
                ? $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <em>&lt;url unavailable&gt;</em>"
                : $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <a href=\"{encodedEnvironmentUrl}\" target=\"_blank\" rel=\"noopener\">{encodedEnvironmentUrl}</a>";

            return HtmlTemplateRenderer.Render("MetadataExplorerTemplate.html")
                .Replace("{{ENVIRONMENT_INFO_HTML}}", environmentInfoHtml, StringComparison.Ordinal);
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

                if (connection is not ServiceClient serviceClient)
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
                if (organization is not null && organization.Attributes.TryGetValue("environmentid", out var environmentIdValue))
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

        private static string? TryReadServiceClientEnvironmentId(ServiceClient serviceClient)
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

        private sealed class MetadataCache
        {
            private readonly SemaphoreSlim gate = new(1, 1);
            private MetadataCatalogSnapshot? catalogSnapshot;
            private IReadOnlyList<SolutionOptionResponse>? solutions;
            private readonly Dictionary<string, MetadataSnapshot> snapshotsBySolution = new(StringComparer.OrdinalIgnoreCase);

            public async Task<IReadOnlyList<SolutionOptionResponse>> GetSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken)
            {
                if (solutions is not null)
                {
                    return solutions;
                }

                await gate.WaitAsync(cancellationToken);
                try
                {
                    if (solutions is not null)
                    {
                        return solutions;
                    }

                    return EnsureSolutionsLoadedUnsafe(connection);
                }
                finally
                {
                    gate.Release();
                }
            }

            public async Task<MetadataSnapshot> GetForSolutionAsync(
                ServiceClient connection,
                string solutionUniqueName,
                string? environmentId,
                CancellationToken cancellationToken)
            {
                if (snapshotsBySolution.TryGetValue(solutionUniqueName, out var cached))
                {
                    return cached;
                }

                await gate.WaitAsync(cancellationToken);
                try
                {
                    if (snapshotsBySolution.TryGetValue(solutionUniqueName, out cached))
                    {
                        return cached;
                    }

                    var solutionItems = EnsureSolutionsLoadedUnsafe(connection);
                    var solution = solutionItems.FirstOrDefault(item =>
                        string.Equals(item.UniqueName, solutionUniqueName, StringComparison.OrdinalIgnoreCase));

                    if (solution is null)
                    {
                        throw new InvalidOperationException($"Solution '{solutionUniqueName}' was not found.");
                    }

                    var catalog = EnsureCatalogLoadedUnsafe(connection);
                    var solutionEntityMetadataIds = GetSolutionEntityMetadataIds(connection, solution.SolutionId);

                    var tables = catalog.TablesByMetadataId
                        .Where(entry => solutionEntityMetadataIds.Contains(entry.Key))
                        .Select(entry => ToTableResponse(entry.Value, environmentId))
                        .OrderBy(table => table.LogicalName, StringComparer.OrdinalIgnoreCase)
                        .ToArray();

                    var snapshot = new MetadataSnapshot(tables);
                    snapshotsBySolution[solution.UniqueName] = snapshot;
                    return snapshot;
                }
                finally
                {
                    gate.Release();
                }
            }

            private MetadataCatalogSnapshot EnsureCatalogLoadedUnsafe(ServiceClient connection)
            {
                if (catalogSnapshot is not null)
                {
                    return catalogSnapshot;
                }

                var response = (RetrieveAllEntitiesResponse)connection.Execute(new RetrieveAllEntitiesRequest
                {
                    EntityFilters = EntityFilters.Entity | EntityFilters.Attributes,
                    RetrieveAsIfPublished = true
                });

                var tablesByMetadataId = (response.EntityMetadata ?? [])
                    .Where(entity => entity.MetadataId.HasValue)
                    .ToDictionary(entity => entity.MetadataId!.Value, entity => entity);

                catalogSnapshot = new MetadataCatalogSnapshot(tablesByMetadataId);
                return catalogSnapshot;
            }

            private IReadOnlyList<SolutionOptionResponse> EnsureSolutionsLoadedUnsafe(ServiceClient connection)
            {
                if (solutions is not null)
                {
                    return solutions;
                }

                var query = new QueryExpression("solution")
                {
                    ColumnSet = new ColumnSet("solutionid", "uniquename", "friendlyname")
                };
                query.Criteria.AddCondition("uniquename", ConditionOperator.NotNull);
                query.AddOrder("uniquename", OrderType.Ascending);

                var result = connection.RetrieveMultiple(query).Entities
                    .Select(entity => new SolutionOptionResponse(
                        entity.GetAttributeValue<Guid>("solutionid"),
                        entity.GetAttributeValue<string>("uniquename") ?? string.Empty,
                        entity.GetAttributeValue<string>("friendlyname") ?? string.Empty))
                    .Where(solution => !string.IsNullOrWhiteSpace(solution.UniqueName))
                    .OrderBy(solution => solution.UniqueName, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                solutions = result;
                return result;
            }

            private static HashSet<Guid> GetSolutionEntityMetadataIds(ServiceClient connection, Guid solutionId)
            {
                var query = new QueryExpression("solutioncomponent")
                {
                    ColumnSet = new ColumnSet("objectid", "componenttype")
                };
                query.Criteria.AddCondition("solutionid", ConditionOperator.Equal, solutionId);
                query.Criteria.AddCondition("componenttype", ConditionOperator.Equal, 1);

                var components = connection.RetrieveMultiple(query).Entities;
                var metadataIds = new HashSet<Guid>();
                foreach (var component in components)
                {
                    var metadataId = component.GetAttributeValue<Guid?>("objectid");
                    if (metadataId.HasValue)
                    {
                        metadataIds.Add(metadataId.Value);
                    }
                }

                return metadataIds;
            }

            private static TableMetadataResponse ToTableResponse(EntityMetadata entityMetadata, string? environmentId)
            {
                var columns = (entityMetadata.Attributes ?? [])
                    .Select(ToColumnResponse)
                    .OrderBy(column => column.LogicalName, StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                return new TableMetadataResponse(
                    entityMetadata.LogicalName ?? string.Empty,
                    entityMetadata.SchemaName ?? string.Empty,
                    GetLabel(entityMetadata.DisplayName),
                    GetLabel(entityMetadata.DisplayCollectionName),
                    GetLabel(entityMetadata.Description),
                    entityMetadata.IsCustomEntity.GetValueOrDefault(),
                    entityMetadata.OwnershipType?.ToString() ?? string.Empty,
                    BuildPowerAppsTableUrl(environmentId, entityMetadata.MetadataId),
                    columns.Length,
                    columns);
            }

            private static string? BuildPowerAppsTableUrl(string? environmentId, Guid? entityMetadataId)
            {
                if (!entityMetadataId.HasValue || entityMetadataId.Value == Guid.Empty)
                {
                    return null;
                }

                if (string.IsNullOrWhiteSpace(environmentId))
                {
                    return $"https://make.powerapps.com/entities/{entityMetadataId.Value:D}";
                }

                return $"https://make.powerapps.com/environments/{Uri.EscapeDataString(environmentId)}/entities/{entityMetadataId.Value:D}";
            }

            private static ColumnMetadataResponse ToColumnResponse(AttributeMetadata attributeMetadata)
            {
                return new ColumnMetadataResponse(
                    attributeMetadata.LogicalName ?? string.Empty,
                    attributeMetadata.SchemaName ?? string.Empty,
                    GetLabel(attributeMetadata.DisplayName),
                    GetLabel(attributeMetadata.Description),
                    attributeMetadata.AttributeTypeName?.Value
                        ?? attributeMetadata.AttributeType?.ToString()
                        ?? "Unknown",
                    attributeMetadata.RequiredLevel?.Value.ToString() ?? "None",
                    attributeMetadata.IsPrimaryId.GetValueOrDefault(),
                    attributeMetadata.IsPrimaryName.GetValueOrDefault(),
                    attributeMetadata.IsValidForRead.GetValueOrDefault(),
                    attributeMetadata.IsValidForCreate.GetValueOrDefault(),
                    attributeMetadata.IsValidForUpdate.GetValueOrDefault(),
                    attributeMetadata.IsValidForAdvancedFind?.Value ?? false,
                    attributeMetadata.IsCustomAttribute.GetValueOrDefault(),
                    attributeMetadata is StringAttributeMetadata stringMetadata ? stringMetadata.MaxLength : null,
                    BuildChoiceSummary(attributeMetadata));
            }

            private static string BuildChoiceSummary(AttributeMetadata attributeMetadata)
            {
                if (attributeMetadata is BooleanAttributeMetadata booleanMetadata)
                {
                    var trueLabel = GetLabel(booleanMetadata.OptionSet?.TrueOption?.Label);
                    var falseLabel = GetLabel(booleanMetadata.OptionSet?.FalseOption?.Label);
                    if (string.IsNullOrWhiteSpace(trueLabel) && string.IsNullOrWhiteSpace(falseLabel))
                    {
                        return string.Empty;
                    }

                    trueLabel = string.IsNullOrWhiteSpace(trueLabel) ? "True" : trueLabel;
                    falseLabel = string.IsNullOrWhiteSpace(falseLabel) ? "False" : falseLabel;
                    return $"false: {falseLabel} | true: {trueLabel}";
                }

                if (attributeMetadata is not EnumAttributeMetadata enumMetadata)
                {
                    return string.Empty;
                }

                var options = enumMetadata.OptionSet?.Options ?? [];
                var choiceItems = options
                    .Where(option => option is not null && option.Value.HasValue)
                    .Select(option =>
                    {
                        var label = GetLabel(option!.Label);
                        label = string.IsNullOrWhiteSpace(label) ? "<no label>" : label;
                        return $"{option.Value!.Value}: {label}";
                    })
                    .Take(60)
                    .ToArray();

                if (choiceItems.Length == 0)
                {
                    return string.Empty;
                }

                var allCount = options.Count(option => option is not null && option.Value.HasValue);
                var suffix = allCount > choiceItems.Length
                    ? $" ... (+{allCount - choiceItems.Length} more)"
                    : string.Empty;
                return string.Join(" | ", choiceItems) + suffix;
            }

            private static string GetLabel(Label? label)
            {
                if (label?.UserLocalizedLabel?.Label is { Length: > 0 } userLabel)
                {
                    return userLabel;
                }

                return label?.LocalizedLabels?
                    .Select(item => item.Label)
                    .FirstOrDefault(item => !string.IsNullOrWhiteSpace(item))
                    ?? string.Empty;
            }
        }

        private sealed record MetadataCatalogSnapshot(
            IReadOnlyDictionary<Guid, EntityMetadata> TablesByMetadataId);

        private sealed record MetadataSnapshot(IReadOnlyList<TableMetadataResponse> Tables);

        private sealed record SolutionOptionResponse(
            Guid SolutionId,
            string UniqueName,
            string FriendlyName);

        private sealed record SolutionsResponse(
            bool Success,
            string? Error,
            IReadOnlyList<SolutionOptionResponse> Solutions)
        {
            public static SolutionsResponse Succeeded(IReadOnlyList<SolutionOptionResponse> solutions)
            {
                return new SolutionsResponse(true, null, solutions);
            }

            public static SolutionsResponse Failed(string error)
            {
                return new SolutionsResponse(false, error, []);
            }
        }

        private sealed record MetadataResponse(
            bool Success,
            string? Error,
            IReadOnlyList<TableMetadataResponse> Tables)
        {
            public static MetadataResponse Succeeded(IReadOnlyList<TableMetadataResponse> tables)
            {
                return new MetadataResponse(true, null, tables);
            }

            public static MetadataResponse Failed(string error)
            {
                return new MetadataResponse(false, error, []);
            }
        }

        private sealed record TableMetadataResponse(
            string LogicalName,
            string SchemaName,
            string DisplayName,
            string DisplayCollectionName,
            string Description,
            bool IsCustomEntity,
            string OwnershipType,
            string? PowerAppsUrl,
            int ColumnCount,
            IReadOnlyList<ColumnMetadataResponse> Columns);

        private sealed record ColumnMetadataResponse(
            string LogicalName,
            string SchemaName,
            string DisplayName,
            string Description,
            string AttributeType,
            string RequiredLevel,
            bool IsPrimaryId,
            bool IsPrimaryName,
            bool IsValidForRead,
            bool IsValidForCreate,
            bool IsValidForUpdate,
            bool IsSearchable,
            bool IsCustomAttribute,
            int? MaxLength,
            string Choices);
    }

    public OpenMetadataExplorerCommand()
        : this(new BrowserMetadataExplorerUiRunner(new DefaultUrlLauncher()))
    {
    }

    public OpenMetadataExplorerCommand(IMetadataExplorerUiRunner uiRunner)
    {
        this.uiRunner = uiRunner;
    }

    public string Name => "Open-MetadataExplorer";
    public string Description => "Opens a metadata explorer UI for quickly searching Dataverse tables and columns.";
    public string Usage => "Usage: Open-MetadataExplorer";
    public bool SuppressProgressIndicator => true;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count > 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var environment = context.GetRequiredActiveEnvironment();
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);

        try
        {
            return await uiRunner.RunAsync(
                context.Output,
                connection,
                environment.Name,
                environment.GetUrl(),
                cancellationToken);
        }
        catch (Exception exception) when (
            (cancellationToken.IsCancellationRequested && IsCancellationShutdownException(exception))
            || IsUiCloseRaceException(exception))
        {
            return 0;
        }
    }

    private static bool IsCancellationShutdownException(Exception exception)
    {
        if (exception is ObjectDisposedException)
        {
            return true;
        }

        if (exception is IOException)
        {
            return true;
        }

        if (exception.Message.Contains("ThreadPoolBoundHandle", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return exception.InnerException is not null && IsCancellationShutdownException(exception.InnerException);
    }

    private static bool IsUiCloseRaceException(Exception exception)
    {
        if (exception is InvalidOperationException invalidOperationException
            && invalidOperationException.Message.Contains("response has been submitted", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return exception.InnerException is not null && IsUiCloseRaceException(exception.InnerException);
    }
}
