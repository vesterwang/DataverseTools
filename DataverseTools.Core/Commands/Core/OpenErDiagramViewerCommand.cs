using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Query;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenErDiagramViewerCommand : IToolCommand
{
    private readonly IErDiagramViewerUiRunner uiRunner;

    public interface IErDiagramViewerUiRunner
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

    private sealed class BrowserErDiagramViewerUiRunner(
        ISolutionErDiagramOperations operations,
        IUrlLauncher launcher) : IErDiagramViewerUiRunner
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
            var port = GetAvailablePort();
            var baseUrl = $"http://127.0.0.1:{port}/";

            using var listener = new HttpListener();
            listener.Prefixes.Add(baseUrl);
            listener.Start();

            try
            {
                launcher.Open(baseUrl);
            }
            catch (Exception exception)
            {
                await output.WriteLineAsync($"Unable to open ER Diagram Viewer UI automatically: {exception.Message}");
                await output.WriteLineAsync($"Open this URL manually: {baseUrl}");
            }

            await output.WriteLineAsync($"ER Diagram Viewer UI opened: {baseUrl}");
            await output.WriteLineAsync("Close the browser tab or press Ctrl+C to stop the command.");

            var shouldStop = false;
            var modelCache = new DiagramModelCache();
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
                    operations,
                    modelCache,
                    environmentName,
                    environmentUrl,
                    cancellationToken);
            }

            return 0;
        }

        private static async Task<bool> HandleRequestAsync(
            HttpListenerContext context,
            ServiceClient connection,
            ISolutionErDiagramOperations operations,
            DiagramModelCache modelCache,
            string environmentName,
            string? environmentUrl,
            CancellationToken cancellationToken)
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/", StringComparison.OrdinalIgnoreCase))
            {
                var selectedSolution = context.Request.QueryString["solution"];
                var showRelationshipLabels = ParseBoolean(context.Request.QueryString["showRelationshipLabels"]);

                DiagramPayload payload;
                string? statusMessage = null;
                if (string.IsNullOrWhiteSpace(selectedSolution))
                {
                    payload = new DiagramPayload("Select a solution", environmentName, showRelationshipLabels, [], []);
                }
                else
                {
                    try
                    {
                        var model = await modelCache.GetOrLoadAsync(connection, operations, selectedSolution, cancellationToken);
                        if (model is null)
                        {
                            payload = new DiagramPayload(selectedSolution, environmentName, showRelationshipLabels, [], []);
                            statusMessage = $"Solution '{selectedSolution}' was not found.";
                        }
                        else
                        {
                            payload = BuildDiagramPayload(selectedSolution, environmentName, showRelationshipLabels, model);
                        }
                    }
                    catch (Exception exception)
                    {
                        payload = new DiagramPayload(selectedSolution, environmentName, showRelationshipLabels, [], []);
                        statusMessage = $"Load diagram failed: {exception.Message}";
                    }
                }

                var html = BuildHtml(environmentName, environmentUrl, showRelationshipLabels, payload, statusMessage);
                await TryWriteTextAsync(context.Response, html, "text/html; charset=utf-8", HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && HtmlTemplateRenderer.TryGetTemplateAsset(path, out var contentType, out var content))
            {
                await TryWriteTextAsync(context.Response, content, contentType, HttpStatusCode.OK);
                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/solutions", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var solutions = GetSolutions(connection);
                    await TryWriteJsonAsync(context.Response, SolutionsResponse.Succeeded(solutions), HttpStatusCode.OK);
                }
                catch (Exception exception)
                {
                    if (!IsResponseWriteException(exception))
                    {
                        await TryWriteJsonAsync(context.Response, SolutionsResponse.Failed(exception.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/entityfields", StringComparison.OrdinalIgnoreCase))
            {
                var solutionName = context.Request.QueryString["solution"];
                var entityName = context.Request.QueryString["entity"];
                if (string.IsNullOrWhiteSpace(solutionName) || string.IsNullOrWhiteSpace(entityName))
                {
                    await TryWriteJsonAsync(context.Response, EntityFieldsResponse.Failed("Query parameters 'solution' and 'entity' are required."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var model = await modelCache.GetOrLoadAsync(connection, operations, solutionName, cancellationToken);
                    if (model is null)
                    {
                        await TryWriteJsonAsync(context.Response, EntityFieldsResponse.Failed($"Solution '{solutionName}' not found."), HttpStatusCode.OK);
                        return false;
                    }

                    var entity = model.Entities.FirstOrDefault(item => string.Equals(item.LogicalName, entityName, StringComparison.OrdinalIgnoreCase));
                    if (entity is null)
                    {
                        await TryWriteJsonAsync(context.Response, EntityFieldsResponse.Failed($"Entity '{entityName}' was not found in solution '{solutionName}'."), HttpStatusCode.OK);
                        return false;
                    }

                    var fields = entity.Fields
                        .Select(field => new DiagramField(
                            field.LogicalName,
                            field.DisplayName,
                            NormalizeFieldTypeName(field.TypeName)))
                        .OrderBy(field => field.LogicalName, StringComparer.OrdinalIgnoreCase)
                        .ToArray();
                    await TryWriteJsonAsync(context.Response, EntityFieldsResponse.Succeeded(fields), HttpStatusCode.OK);
                }
                catch (Exception exception)
                {
                    if (!IsResponseWriteException(exception))
                    {
                        await TryWriteJsonAsync(context.Response, EntityFieldsResponse.Failed(exception.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/diagram", StringComparison.OrdinalIgnoreCase))
            {
                var solutionName = context.Request.QueryString["solution"];
                if (string.IsNullOrWhiteSpace(solutionName))
                {
                    await TryWriteJsonAsync(context.Response, DiagramResponse.Failed("Query parameter 'solution' is required."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var model = await modelCache.GetOrLoadAsync(connection, operations, solutionName, cancellationToken);
                    if (model is null)
                    {
                        await TryWriteJsonAsync(context.Response, DiagramResponse.Failed($"Solution '{solutionName}' not found."), HttpStatusCode.OK);
                        return false;
                    }

                    var payload = BuildDiagramPayload(solutionName, environmentName, false, model);
                    await TryWriteJsonAsync(context.Response, DiagramResponse.Succeeded(payload), HttpStatusCode.OK);
                }
                catch (Exception exception)
                {
                    if (!IsResponseWriteException(exception))
                    {
                        await TryWriteJsonAsync(context.Response, DiagramResponse.Failed(exception.Message), HttpStatusCode.OK);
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

        private static DiagramPayload BuildDiagramPayload(
            string solutionName,
            string environmentName,
            bool showRelationshipLabels,
            SolutionErDiagramModel model)
        {
            var filteredRelationships = model.Relationships
                .Where(relationship => !string.Equals(relationship.FromEntity, relationship.ToEntity, StringComparison.OrdinalIgnoreCase))
                .GroupBy(relationship => BuildEntityPairKey(relationship.FromEntity, relationship.ToEntity), StringComparer.OrdinalIgnoreCase)
                .Select(group => group
                    .OrderBy(relationship => GetRelationshipTypePriority(relationship.RelationshipType))
                    .ThenBy(relationship => string.IsNullOrWhiteSpace(relationship.AttributeName) ? 1 : 0)
                    .ThenBy(relationship => relationship.SchemaName, StringComparer.OrdinalIgnoreCase)
                    .First())
                .ToArray();

            var entities = model.Entities
                .Select(entity => new DiagramEntity(
                    entity.LogicalName,
                    entity.DisplayName,
                    entity.LogicalName,
                    entity.SchemaName,
                    entity.Fields.Count))
                .OrderBy(entity => entity.LogicalName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var relationships = filteredRelationships
                .Select(relationship => new DiagramRelationship(
                    relationship.RelationshipType,
                    relationship.FromEntity,
                    relationship.ToEntity,
                    relationship.FromCardinality,
                    relationship.ToCardinality,
                    relationship.SchemaName,
                    relationship.AttributeName))
                .ToArray();

            return new DiagramPayload(solutionName, environmentName, showRelationshipLabels, entities, relationships);
        }

        private static IReadOnlyList<SolutionOption> GetSolutions(ServiceClient connection)
        {
            var query = new QueryExpression("solution")
            {
                ColumnSet = new ColumnSet("uniquename", "friendlyname")
            };
            query.Criteria.AddCondition("uniquename", ConditionOperator.NotNull);
            query.AddOrder("uniquename", OrderType.Ascending);

            return connection.RetrieveMultiple(query).Entities
                .Select(entity => new SolutionOption(
                    entity.GetAttributeValue<string>("uniquename") ?? string.Empty,
                    entity.GetAttributeValue<string>("friendlyname") ?? string.Empty))
                .Where(solution => !string.IsNullOrWhiteSpace(solution.UniqueName))
                .OrderBy(solution => solution.UniqueName, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static string BuildHtml(
            string environmentName,
            string? environmentUrl,
            bool showRelationshipLabels,
            DiagramPayload payload,
            string? statusMessage)
        {
            var dataJson = JsonSerializer.Serialize(payload, JsonOptions);
            var encodedEnvironmentName = WebUtility.HtmlEncode(environmentName);
            var encodedEnvironmentUrl = WebUtility.HtmlEncode(environmentUrl ?? string.Empty);
            var environmentInfoHtml = string.IsNullOrWhiteSpace(environmentUrl)
                ? $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <em>&lt;url unavailable&gt;</em>"
                : $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <a href=\"{encodedEnvironmentUrl}\" target=\"_blank\" rel=\"noopener\">{encodedEnvironmentUrl}</a>";

            var statusHtml = string.IsNullOrWhiteSpace(statusMessage)
                ? string.Empty
                : $"<div class=\"help\">{HtmlEncode(statusMessage)}</div>";

            return HtmlTemplateRenderer.Render("ErDiagramTemplate.html")
                .Replace("{{SOLUTION_NAME}}", HtmlEncode(payload.Solution), StringComparison.Ordinal)
                .Replace("{{ENVIRONMENT_INFO_HTML}}", environmentInfoHtml, StringComparison.Ordinal)
                .Replace("{{SHOW_RELATIONSHIP_LABELS_CHECKED}}", showRelationshipLabels ? "checked" : string.Empty, StringComparison.Ordinal)
                .Replace("{{STATUS_MESSAGE_HTML}}", statusHtml, StringComparison.Ordinal)
                .Replace("{{DATA_JSON}}", dataJson, StringComparison.Ordinal);
        }

        private static bool ParseBoolean(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.Equals("true", StringComparison.OrdinalIgnoreCase)
                || value.Equals("1", StringComparison.OrdinalIgnoreCase)
                || value.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || value.Equals("on", StringComparison.OrdinalIgnoreCase);
        }

        private static string HtmlEncode(string value)
        {
            return value
                .Replace("&", "&amp;", StringComparison.Ordinal)
                .Replace("<", "&lt;", StringComparison.Ordinal)
                .Replace(">", "&gt;", StringComparison.Ordinal)
                .Replace("\"", "&quot;", StringComparison.Ordinal)
                .Replace("'", "&#39;", StringComparison.Ordinal);
        }

        private static string NormalizeFieldTypeName(string? typeName)
        {
            var normalized = string.IsNullOrWhiteSpace(typeName) ? "Unknown" : typeName.Trim();
            if (normalized.Length > 4 && normalized.EndsWith("Type", StringComparison.OrdinalIgnoreCase))
            {
                return normalized[..^4];
            }

            return normalized;
        }

        private static string BuildEntityPairKey(string entityA, string entityB)
        {
            var pair = new[] { entityA ?? string.Empty, entityB ?? string.Empty }
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            return $"{pair[0]}|{pair[1]}";
        }

        private static int GetRelationshipTypePriority(string? relationshipType)
        {
            return relationshipType?.ToUpperInvariant() switch
            {
                "N:1" => 0,
                "1:N" => 0,
                "1:1" => 1,
                "N:N" => 2,
                _ => 3
            };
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

        private sealed record SolutionsResponse(
            bool Success,
            string? Error,
            IReadOnlyList<SolutionOption> Solutions)
        {
            public static SolutionsResponse Succeeded(IReadOnlyList<SolutionOption> solutions)
            {
                return new SolutionsResponse(true, null, solutions);
            }

            public static SolutionsResponse Failed(string error)
            {
                return new SolutionsResponse(false, error, []);
            }
        }

        private sealed record DiagramResponse(
            bool Success,
            string? Error,
            DiagramPayload? Data)
        {
            public static DiagramResponse Succeeded(DiagramPayload data)
            {
                return new DiagramResponse(true, null, data);
            }

            public static DiagramResponse Failed(string error)
            {
                return new DiagramResponse(false, error, null);
            }
        }

        private sealed record EntityFieldsResponse(
            bool Success,
            string? Error,
            IReadOnlyList<DiagramField> Fields)
        {
            public static EntityFieldsResponse Succeeded(IReadOnlyList<DiagramField> fields)
            {
                return new EntityFieldsResponse(true, null, fields);
            }

            public static EntityFieldsResponse Failed(string error)
            {
                return new EntityFieldsResponse(false, error, []);
            }
        }

        private sealed record SolutionOption(string UniqueName, string FriendlyName);

        private sealed record DiagramPayload(
            string Solution,
            string Environment,
            bool ShowRelationshipLabels,
            IReadOnlyList<DiagramEntity> Entities,
            IReadOnlyList<DiagramRelationship> Relationships);

        private sealed record DiagramEntity(
            string Id,
            string Label,
            string LogicalName,
            string SchemaName,
            int FieldCount);

        private sealed record DiagramField(
            string LogicalName,
            string DisplayName,
            string TypeName);

        private sealed record DiagramRelationship(
            string Type,
            string From,
            string To,
            string FromCardinality,
            string ToCardinality,
            string SchemaName,
            string? AttributeName);

        private sealed class DiagramModelCache
        {
            private readonly SemaphoreSlim gate = new(1, 1);
            private readonly Dictionary<string, SolutionErDiagramModel?> cache = new(StringComparer.OrdinalIgnoreCase);

            public async Task<SolutionErDiagramModel?> GetOrLoadAsync(
                ServiceClient connection,
                ISolutionErDiagramOperations operations,
                string solutionUniqueName,
                CancellationToken cancellationToken)
            {
                if (cache.TryGetValue(solutionUniqueName, out var existing))
                {
                    return existing;
                }

                await gate.WaitAsync(cancellationToken);
                try
                {
                    if (cache.TryGetValue(solutionUniqueName, out existing))
                    {
                        return existing;
                    }

                    var loaded = await operations.GetDiagramModelAsync(connection, solutionUniqueName, cancellationToken);
                    cache[solutionUniqueName] = loaded;
                    return loaded;
                }
                finally
                {
                    gate.Release();
                }
            }
        }
    }

    public OpenErDiagramViewerCommand()
        : this(new BrowserErDiagramViewerUiRunner(
            new DataverseSolutionErDiagramOperations(),
            new DefaultUrlLauncher()))
    {
    }

    public OpenErDiagramViewerCommand(IErDiagramViewerUiRunner uiRunner)
    {
        this.uiRunner = uiRunner ?? throw new ArgumentNullException(nameof(uiRunner));
    }

    public string Name => "Open-ErDiagramViewer";
    public string Description => "Opens an interactive ER diagram viewer for entities and relationships in a Dataverse solution.";
    public string Usage => "Usage: Open-ErDiagramViewer";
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
