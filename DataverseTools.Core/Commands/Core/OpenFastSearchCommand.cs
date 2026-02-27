using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Runtime;
using DataverseTools.Core.Abstractions;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenFastSearchCommand : IToolCommand
{
    private readonly IFastSearchOperations operations;
    private readonly IFastSearchUiRunner uiRunner;

    public interface IFastSearchUiRunner
    {
        Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            IFastSearchOperations operations,
            string environmentName,
            string? environmentUrl,
            int defaultPageSize,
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

    private sealed class BrowserFastSearchUiRunner(IUrlLauncher launcher) : IFastSearchUiRunner
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public async Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            IFastSearchOperations operations,
            string environmentName,
            string? environmentUrl,
            int defaultPageSize,
            CancellationToken cancellationToken)
        {
            var metadataCache = new MetadataCache();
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
                await output.WriteLineAsync($"Unable to open Fast Search UI automatically: {ex.Message}");
                await output.WriteLineAsync($"Open this URL manually: {baseUrl}");
            }

            await output.WriteLineAsync($"Fast Search UI opened: {baseUrl}");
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
                    operations,
                    metadataCache,
                    environmentName,
                    environmentUrl,
                    defaultPageSize,
                    cancellationToken);
            }

            return 0;
        }

        private static async Task<bool> HandleRequestAsync(
            HttpListenerContext context,
            ServiceClient connection,
            IFastSearchOperations operations,
            MetadataCache metadataCache,
            string environmentName,
            string? environmentUrl,
            int defaultPageSize,
            CancellationToken cancellationToken)
        {
            var path = context.Request.Url?.AbsolutePath ?? "/";

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/", StringComparison.OrdinalIgnoreCase))
            {
                var html = BuildHtml(defaultPageSize, environmentName, environmentUrl);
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
                && path.Equals("/api/metadata", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var metadata = await metadataCache.GetAsync(connection, cancellationToken);
                    await TryWriteJsonAsync(context.Response, MetadataResponse.Succeeded(metadata.Tables, metadata.FieldsByTable), HttpStatusCode.OK);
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
                && path.Equals("/api/search", StringComparison.OrdinalIgnoreCase))
            {
                var request = await DeserializeBodyAsync<SearchRequest>(context.Request);
                if (request is null)
                {
                    await TryWriteJsonAsync(context.Response, SearchResponse.Failed("Invalid request."), HttpStatusCode.BadRequest);
                    return false;
                }

                var pageSize = request.PageSize is > 0 and <= 500 ? request.PageSize.Value : defaultPageSize;

                if (!FastSearchSqlParser.TryParse(request.Query, out var query, out var parseError) || query is null)
                {
                    await TryWriteJsonAsync(context.Response, SearchResponse.Failed(parseError ?? "Invalid SQL-style query."), HttpStatusCode.OK);
                    return false;
                }

                try
                {
                    var pageNumber = request.PageNumber <= 0 ? 1 : request.PageNumber;
                    string? translatedQuery = null;
                    if (request.IncludeTranslatedQuery && operations is IFastSearchQueryTranslator translator)
                    {
                        try
                        {
                            translatedQuery = await translator.TranslateQueryAsync(
                                connection,
                                query,
                                pageNumber,
                                pageSize,
                                request.PagingCookie,
                                cancellationToken);
                        }
                        catch (Exception ex)
                        {
                            translatedQuery = $"Translation failed: {ex.Message}";
                        }
                    }

                    var page = await operations.QueryPageAsync(
                        connection,
                        query,
                        pageNumber,
                        pageSize,
                        request.PagingCookie,
                        cancellationToken);

                    var response = SearchResponse.Succeeded(
                        query.EntityLogicalName,
                        page.PageNumber,
                        pageSize,
                        page.MoreRecords,
                        page.NextPagingCookie,
                        page.TotalRecordCount,
                        page.TotalPageCount,
                        query.SelectedColumns
                            .Select(column => new SearchColumnResponse(column.OutputName, column.SourceEntity, column.AttributeName))
                            .ToArray(),
                        page.Rows.Select(row => new SearchRowResponse(row.RecordId, row.Values)).ToArray(),
                        translatedQuery);

                    await TryWriteJsonAsync(context.Response, response, HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, SearchResponse.Failed(ex.Message), HttpStatusCode.OK);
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

        private static async Task<T?> DeserializeBodyAsync<T>(HttpListenerRequest request)
        {
            using var reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8, leaveOpen: true);
            var payload = await reader.ReadToEndAsync();
            if (string.IsNullOrWhiteSpace(payload))
            {
                return default;
            }

            return JsonSerializer.Deserialize<T>(payload, JsonOptions);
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

        private static string BuildHtml(int defaultPageSize, string environmentName, string? environmentUrl)
        {
            var encodedEnvironmentName = WebUtility.HtmlEncode(environmentName);
            var encodedEnvironmentUrl = WebUtility.HtmlEncode(environmentUrl ?? string.Empty);
            var environmentInfoHtml = string.IsNullOrWhiteSpace(environmentUrl)
                ? $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <em>&lt;url unavailable&gt;</em>"
                : $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <a href=\"{encodedEnvironmentUrl}\" target=\"_blank\" rel=\"noopener\">{encodedEnvironmentUrl}</a>";

            return HtmlTemplateRenderer.Render("FastSearchTemplate.html")
                .Replace("{{ENVIRONMENT_INFO_HTML}}", environmentInfoHtml, StringComparison.Ordinal)
                .Replace("__DEFAULT_PAGE_SIZE__", defaultPageSize.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("__ENVIRONMENT_URL_JSON__", JsonSerializer.Serialize(environmentUrl ?? string.Empty), StringComparison.Ordinal);
        }

        private sealed class MetadataCache
        {
            private readonly SemaphoreSlim gate = new(1, 1);
            private MetadataSnapshot? snapshot;

            public async Task<MetadataSnapshot> GetAsync(ServiceClient connection, CancellationToken cancellationToken)
            {
                if (snapshot is not null)
                {
                    return snapshot;
                }

                await gate.WaitAsync(cancellationToken);
                try
                {
                    if (snapshot is not null)
                    {
                        return snapshot;
                    }

                    var response = (RetrieveAllEntitiesResponse)connection.Execute(new RetrieveAllEntitiesRequest
                    {
                        EntityFilters = EntityFilters.Entity | EntityFilters.Attributes,
                        RetrieveAsIfPublished = true
                    });

                    var entities = response.EntityMetadata ?? [];
                    var tables = entities
                        .Select(entity => entity.LogicalName)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Select(name => name!)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                        .ToArray();

                    var fieldsByTable = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entity in entities)
                    {
                        var logicalName = entity.LogicalName;
                        if (string.IsNullOrWhiteSpace(logicalName))
                        {
                            continue;
                        }

                        var fields = (entity.Attributes ?? [])
                            .Select(attribute => attribute.LogicalName)
                            .Where(name => !string.IsNullOrWhiteSpace(name))
                            .Select(name => name!)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                            .ToArray();

                        fieldsByTable[logicalName] = fields;
                    }

                    snapshot = new MetadataSnapshot(tables, fieldsByTable);
                    return snapshot;
                }
                finally
                {
                    gate.Release();
                }
            }
        }

        private sealed record MetadataSnapshot(
            IReadOnlyList<string> Tables,
            IReadOnlyDictionary<string, IReadOnlyList<string>> FieldsByTable);

        private sealed record SearchRequest(
            string Query,
            int PageNumber,
            int? PageSize,
            string? PagingCookie,
            bool IncludeTranslatedQuery);

        private sealed record MetadataResponse(
            bool Success,
            string? Error,
            IReadOnlyList<string> Tables,
            IReadOnlyDictionary<string, IReadOnlyList<string>> FieldsByTable)
        {
            public static MetadataResponse Succeeded(
                IReadOnlyList<string> tables,
                IReadOnlyDictionary<string, IReadOnlyList<string>> fieldsByTable)
            {
                return new MetadataResponse(true, null, tables, fieldsByTable);
            }

            public static MetadataResponse Failed(string error)
            {
                return new MetadataResponse(false, error, [], new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase));
            }
        }

        private sealed record SearchResponse(
            bool Success,
            string? Error,
            string? EntityLogicalName,
            int PageNumber,
            int PageSize,
            bool MoreRecords,
            string? NextPagingCookie,
            int? TotalRecordCount,
            int? TotalPageCount,
            IReadOnlyList<SearchColumnResponse> Columns,
            IReadOnlyList<SearchRowResponse> Rows,
            string? TranslatedQuery)
        {
            public static SearchResponse Succeeded(
                string entityLogicalName,
                int pageNumber,
                int pageSize,
                bool moreRecords,
                string? nextPagingCookie,
                int? totalRecordCount,
                int? totalPageCount,
                IReadOnlyList<SearchColumnResponse> columns,
                IReadOnlyList<SearchRowResponse> rows,
                string? translatedQuery)
            {
                return new SearchResponse(
                    true,
                    null,
                    entityLogicalName,
                    pageNumber,
                    pageSize,
                    moreRecords,
                    nextPagingCookie,
                    totalRecordCount,
                    totalPageCount,
                    columns,
                    rows,
                    translatedQuery);
            }

            public static SearchResponse Failed(string error)
            {
                return new SearchResponse(
                    false,
                    error,
                    null,
                    0,
                    0,
                    false,
                    null,
                    null,
                    null,
                    [],
                    [],
                    null);
            }
        }

        private sealed record SearchColumnResponse(
            string Name,
            string? SourceEntity,
            string AttributeName);

        private sealed record SearchRowResponse(
            string RecordId,
            IReadOnlyDictionary<string, string> Values);
    }

    public OpenFastSearchCommand()
        : this(new DataverseFastSearchOperations(), new BrowserFastSearchUiRunner(new DefaultUrlLauncher()))
    {
    }

    public OpenFastSearchCommand(IFastSearchOperations operations, IFastSearchUiRunner uiRunner)
    {
        this.operations = operations;
        this.uiRunner = uiRunner;
    }

    public string Name => "Open-FastSearch";
    public string Description => "Opens a fast-search UI for SQL-style Dataverse queries.";
    public string Usage => "Usage: Open-FastSearch";
    public bool SuppressProgressIndicator => true;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        const int pageSize = 20;

        var environment = context.GetRequiredActiveEnvironment();
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);

        try
        {
            return await uiRunner.RunAsync(
                context.Output,
                connection,
                operations,
                environment.Name,
                environment.GetUrl(),
                pageSize,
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
