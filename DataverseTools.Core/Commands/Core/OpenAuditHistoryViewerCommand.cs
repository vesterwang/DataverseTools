
using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;
using Microsoft.Xrm.Sdk.Metadata;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenAuditHistoryViewerCommand : IToolCommand
{
    private readonly IAuditHistoryViewerUiRunner uiRunner;

    public interface IAuditHistoryViewerUiRunner
    {
        Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            string environmentName,
            string? environmentUrl,
            CancellationToken cancellationToken);
    }

    public interface IAuditHistoryProvider
    {
        Task<AuditPageData> SearchAsync(ServiceClient connection, AuditSearchRequestData request, CancellationToken cancellationToken);
        Task<AuditHistoryData> GetHistoryAsync(ServiceClient connection, AuditHistoryRequestData request, CancellationToken cancellationToken);
        Task<AuditDetailData> GetDetailAsync(ServiceClient connection, Guid auditId, CancellationToken cancellationToken);
        Task<AuditRowData?> GetAuditRowAsync(ServiceClient connection, Guid auditId, CancellationToken cancellationToken);
        Task<RestoreResultData> RestoreDeletedRecordAsync(ServiceClient connection, AuditRestoreRequestData request, CancellationToken cancellationToken);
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

    private sealed class BrowserAuditHistoryViewerUiRunner(
        IUrlLauncher launcher,
        IAuditHistoryProvider provider) : IAuditHistoryViewerUiRunner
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
            const int defaultPageSize = 100;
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
                await output.WriteLineAsync($"Unable to open Audit History Viewer UI automatically: {ex.Message}");
                await output.WriteLineAsync($"Open this URL manually: {baseUrl}");
            }

            await output.WriteLineAsync($"Audit History Viewer UI opened: {baseUrl}");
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
                    provider,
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
            IAuditHistoryProvider provider,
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
                && HtmlTemplateRenderer.TryGetTemplateAsset(path, out var contentType, out var content))
            {
                await TryWriteTextAsync(context.Response, content, contentType, HttpStatusCode.OK);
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
                var request = await DeserializeBodyAsync<AuditSearchRequest>(context.Request);
                if (request is null)
                {
                    await TryWriteJsonAsync(context.Response, AuditSearchResponse.Failed("Invalid request payload."), HttpStatusCode.BadRequest);
                    return false;
                }

                var pageNumber = request.PageNumber <= 0 ? 1 : request.PageNumber;
                var pageSize = request.PageSize is > 0 and <= 500 ? request.PageSize.Value : defaultPageSize;

                var normalizedRequest = new AuditSearchRequestData(
                    request.QueryText,
                    pageNumber,
                    pageSize,
                    request.PagingCookie);

                try
                {
                    var page = await provider.SearchAsync(connection, normalizedRequest, cancellationToken);
                    await TryWriteJsonAsync(context.Response, AuditSearchResponse.Succeeded(page), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, AuditSearchResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/history", StringComparison.OrdinalIgnoreCase))
            {
                var recordIdText = context.Request.QueryString["recordId"];
                if (!Guid.TryParse(recordIdText, out var recordId) || recordId == Guid.Empty)
                {
                    await TryWriteJsonAsync(context.Response, AuditHistoryResponse.Failed("Query parameter 'recordId' must be a valid GUID."), HttpStatusCode.BadRequest);
                    return false;
                }

                var request = new AuditHistoryRequestData(
                    recordId,
                    context.Request.QueryString["entityLogicalName"]);

                try
                {
                    var history = await provider.GetHistoryAsync(connection, request, cancellationToken);
                    await TryWriteJsonAsync(context.Response, AuditHistoryResponse.Succeeded(history), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, AuditHistoryResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/detail", StringComparison.OrdinalIgnoreCase))
            {
                var auditIdText = context.Request.QueryString["auditId"];
                if (!Guid.TryParse(auditIdText, out var auditId) || auditId == Guid.Empty)
                {
                    await TryWriteJsonAsync(context.Response, AuditDetailResponse.Failed("Query parameter 'auditId' must be a valid GUID."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var detail = await provider.GetDetailAsync(connection, auditId, cancellationToken);
                    await TryWriteJsonAsync(context.Response, AuditDetailResponse.Succeeded(detail), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, AuditDetailResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/audit-row", StringComparison.OrdinalIgnoreCase))
            {
                var auditIdText = context.Request.QueryString["auditId"];
                if (!Guid.TryParse(auditIdText, out var auditId) || auditId == Guid.Empty)
                {
                    await TryWriteJsonAsync(context.Response, AuditRowResponse.Failed("Query parameter 'auditId' must be a valid GUID."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var row = await provider.GetAuditRowAsync(connection, auditId, cancellationToken);
                    if (row is null)
                    {
                        await TryWriteJsonAsync(context.Response, AuditRowResponse.Failed("Audit row not found."), HttpStatusCode.OK);
                    }
                    else
                    {
                        await TryWriteJsonAsync(context.Response, AuditRowResponse.Succeeded(row), HttpStatusCode.OK);
                    }
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, AuditRowResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/restore", StringComparison.OrdinalIgnoreCase))
            {
                var request = await DeserializeBodyAsync<RestoreRequest>(context.Request);
                if (request is null
                    || string.IsNullOrWhiteSpace(request.EntityLogicalName)
                    || !Guid.TryParse(request.RecordId, out var recordId)
                    || recordId == Guid.Empty)
                {
                    await TryWriteJsonAsync(context.Response, RestoreResponse.Failed("Request must include valid entityLogicalName and recordId GUID."), HttpStatusCode.BadRequest);
                    return false;
                }

                Guid? auditId = null;
                if (!string.IsNullOrWhiteSpace(request.AuditId) && Guid.TryParse(request.AuditId, out var parsedAuditId) && parsedAuditId != Guid.Empty)
                {
                    auditId = parsedAuditId;
                }

                var normalizedRequest = new AuditRestoreRequestData(
                    request.EntityLogicalName.Trim(),
                    recordId,
                    auditId,
                    request.AllowCreateFallback);
                try
                {
                    var result = await provider.RestoreDeletedRecordAsync(connection, normalizedRequest, cancellationToken);
                    await TryWriteJsonAsync(context.Response, RestoreResponse.Succeeded(result), HttpStatusCode.OK);
                }
                catch (RestoreRequiresConfirmationException ex)
                {
                    await TryWriteJsonAsync(context.Response, RestoreResponse.ConfirmationRequired(ex.Message), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, RestoreResponse.Failed(ex.Message), HttpStatusCode.OK);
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

        private static async Task<T?> DeserializeBodyAsync<T>(HttpListenerRequest request)
        {
            if (!request.HasEntityBody)
            {
                return default;
            }

            try
            {
                return await JsonSerializer.DeserializeAsync<T>(request.InputStream, JsonOptions);
            }
            catch (JsonException)
            {
                return default;
            }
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
            if (exception is InvalidOperationException invalidOperationException)
            {
                var message = invalidOperationException.Message;
                if (message.Contains("closed", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("disposed", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("abort", StringComparison.OrdinalIgnoreCase)
                    || message.Contains("listener", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return exception.InnerException is not null && IsListenerShutdownException(exception.InnerException);
        }

        private static async Task TryWriteJsonAsync(HttpListenerResponse response, object payload, HttpStatusCode statusCode)
        {
            var json = JsonSerializer.Serialize(payload, JsonOptions);
            await TryWriteTextAsync(response, json, "application/json; charset=utf-8", statusCode);
        }

        private static async Task TryWriteTextAsync(HttpListenerResponse response, string text, string contentType, HttpStatusCode statusCode)
        {
            try
            {
                if (response.OutputStream.CanWrite)
                {
                    response.StatusCode = (int)statusCode;
                    response.ContentType = contentType;
                    var bytes = Encoding.UTF8.GetBytes(text);
                    await response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                }
            }
            catch (Exception exception) when (IsResponseWriteException(exception))
            {
            }
            finally
            {
                response.Close();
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

            return HtmlTemplateRenderer.Render("AuditHistoryViewerTemplate.html")
                .Replace("{{ENVIRONMENT_INFO_HTML}}", environmentInfoHtml, StringComparison.Ordinal)
                .Replace("__DEFAULT_PAGE_SIZE__", defaultPageSize.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
                .Replace("__DEFAULT_QUERY_JSON__", JsonSerializer.Serialize(DefaultAuditHistoryProvider.DefaultQuery), StringComparison.Ordinal)
                .Replace("__ENVIRONMENT_URL_JSON__", JsonSerializer.Serialize(environmentUrl ?? string.Empty), StringComparison.Ordinal);
        }

        private sealed record AuditSearchRequest(
            string? QueryText,
            int PageNumber,
            int? PageSize,
            string? PagingCookie);

        private sealed record AuditSearchResponse(
            bool Success,
            string? Error,
            AuditPageData? Data)
        {
            public static AuditSearchResponse Succeeded(AuditPageData data)
            {
                return new AuditSearchResponse(true, null, data);
            }

            public static AuditSearchResponse Failed(string error)
            {
                return new AuditSearchResponse(false, error, null);
            }
        }

        private sealed record AuditDetailResponse(
            bool Success,
            string? Error,
            AuditDetailData? Data)
        {
            public static AuditDetailResponse Succeeded(AuditDetailData data)
            {
                return new AuditDetailResponse(true, null, data);
            }

            public static AuditDetailResponse Failed(string error)
            {
                return new AuditDetailResponse(false, error, null);
            }
        }

        private sealed record AuditHistoryResponse(
            bool Success,
            string? Error,
            AuditHistoryData? Data)
        {
            public static AuditHistoryResponse Succeeded(AuditHistoryData data)
            {
                return new AuditHistoryResponse(true, null, data);
            }

            public static AuditHistoryResponse Failed(string error)
            {
                return new AuditHistoryResponse(false, error, null);
            }
        }

        private sealed record AuditRowResponse(
            bool Success,
            string? Error,
            AuditRowData? Data)
        {
            public static AuditRowResponse Succeeded(AuditRowData data)
            {
                return new AuditRowResponse(true, null, data);
            }

            public static AuditRowResponse Failed(string error)
            {
                return new AuditRowResponse(false, error, null);
            }
        }

        private sealed record RestoreRequest(
            string? EntityLogicalName,
            string? RecordId,
            string? AuditId,
            bool AllowCreateFallback);

        private sealed record RestoreResponse(
            bool Success,
            string? Error,
            RestoreResultData? Data,
            bool RequiresConfirmation,
            string? ConfirmationMessage)
        {
            public static RestoreResponse Succeeded(RestoreResultData data)
            {
                return new RestoreResponse(true, null, data, false, null);
            }

            public static RestoreResponse Failed(string error)
            {
                return new RestoreResponse(false, error, null, false, null);
            }

            public static RestoreResponse ConfirmationRequired(string message)
            {
                return new RestoreResponse(false, null, null, true, message);
            }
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
    }

    private sealed class DefaultAuditHistoryProvider(IFastSearchOperations fastSearchOperations) : IAuditHistoryProvider
    {
        public const string DefaultQuery = "FROM contact\nSELECT fullname\nORDER BY createdon DESC";

        public async Task<AuditPageData> SearchAsync(ServiceClient connection, AuditSearchRequestData request, CancellationToken cancellationToken)
        {
            var rawQuery = string.IsNullOrWhiteSpace(request.QueryText) ? DefaultQuery : request.QueryText.Trim();

            if (!FastSearchSqlParser.TryParse(rawQuery, out var parsedQuery, out var parseError) || parsedQuery is null)
            {
                throw new InvalidOperationException(parseError ?? "Invalid SQL-style query.");
            }

            var effectiveQuery = SanitizeSelectedColumnsForAudit(parsedQuery);
            ValidateSearchQuery(effectiveQuery);

            var page = await fastSearchOperations.QueryPageAsync(
                connection,
                effectiveQuery,
                request.PageNumber,
                request.PageSize,
                request.PagingCookie,
                cancellationToken);

            var rows = page.Rows
                .Select(row => new SearchRowData(row.RecordId, effectiveQuery.EntityLogicalName, row.Values))
                .ToArray();

            return new AuditPageData(rows, request.PageNumber, request.PageSize, page.MoreRecords, page.NextPagingCookie);
        }

        public Task<AuditHistoryData> GetHistoryAsync(ServiceClient connection, AuditHistoryRequestData request, CancellationToken cancellationToken)
        {
            if (request.RecordId == Guid.Empty)
            {
                return Task.FromResult(new AuditHistoryData([], false));
            }
            var auditQuery = new QueryExpression("audit")
            {
                ColumnSet = new ColumnSet("auditid", "createdon", "operation", "action", "userid", "objectid", "objecttypecode", "transactionid", "attributemask", "changedata"),
                NoLock = true,
                TopCount = 500
            };
            auditQuery.Criteria.AddCondition("objectid", ConditionOperator.Equal, request.RecordId);
            auditQuery.AddOrder("createdon", OrderType.Descending);

            cancellationToken.ThrowIfCancellationRequested();
            var auditEntities = connection.RetrieveMultiple(auditQuery);
            var rows = auditEntities.Entities
                .Select(MapAuditRow)
                .ToArray();

            return Task.FromResult(new AuditHistoryData(rows, auditEntities.MoreRecords));
        }

        public Task<AuditDetailData> GetDetailAsync(ServiceClient connection, Guid auditId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var response = (RetrieveAuditDetailsResponse)connection.Execute(new RetrieveAuditDetailsRequest { AuditId = auditId });
            var detail = response.AuditDetail;
            if (detail is null)
            {
                return Task.FromResult(new AuditDetailData(auditId, "Unknown", [], "No detail payload was returned."));
            }

            if (detail is AttributeAuditDetail attributeDetail)
            {
                var changes = BuildAttributeChanges(attributeDetail);
                var summary = changes.Count == 0 ? "No changed attributes were returned." : $"{changes.Count} attribute value(s) changed.";
                return Task.FromResult(new AuditDetailData(auditId, nameof(AttributeAuditDetail), changes, summary));
            }

            return Task.FromResult(new AuditDetailData(
                auditId,
                detail.GetType().Name,
                [],
                "Audit detail type is not attribute-based. Raw value transitions are unavailable for this event type."));
        }

        public Task<AuditRowData?> GetAuditRowAsync(ServiceClient connection, Guid auditId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (auditId == Guid.Empty)
            {
                return Task.FromResult<AuditRowData?>(null);
            }

            var query = new QueryExpression("audit")
            {
                ColumnSet = new ColumnSet(true),
                NoLock = true,
                TopCount = 1
            };
            query.Criteria.AddCondition("auditid", ConditionOperator.Equal, auditId);

            var result = connection.RetrieveMultiple(query);
            var entity = result.Entities.FirstOrDefault();
            return Task.FromResult(entity is null ? null : MapAuditRow(entity));
        }

        private static void ValidateSearchQuery(FastSearchQuery query)
        {
            if (query.IsAggregateQuery || query.GroupBy.Count > 0)
            {
                throw new InvalidOperationException("GROUP BY and aggregate queries are not supported in this viewer.");
            }

            if (query.SelectAllColumns)
            {
                throw new InvalidOperationException("SELECT * is not supported. Select up to 10 fields explicitly.");
            }

            if (query.SelectedColumns.Count == 0)
            {
                throw new InvalidOperationException("Select at least 1 field.");
            }

            if (query.SelectedColumns.Count > 10)
            {
                throw new InvalidOperationException("Select up to 10 fields.");
            }
        }

        public Task<RestoreResultData> RestoreDeletedRecordAsync(ServiceClient connection, AuditRestoreRequestData request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(request.EntityLogicalName) || request.RecordId == Guid.Empty)
            {
                throw new InvalidOperationException("Restore requires a valid entity logical name and record id.");
            }

            try
            {
                var target = new Entity(request.EntityLogicalName)
                {
                    Id = request.RecordId
                };
                target["statecode"] = new OptionSetValue(0);

                var defaultActiveStatusCode = TryGetDefaultStatusCodeForState(connection, request.EntityLogicalName, 0);
                if (defaultActiveStatusCode.HasValue)
                {
                    target["statuscode"] = new OptionSetValue(defaultActiveStatusCode.Value);
                }

                var restoreRequest = new OrganizationRequest("Restore")
                {
                    ["Target"] = target
                };

                connection.Execute(restoreRequest);
                return Task.FromResult(new RestoreResultData(request.EntityLogicalName, request.RecordId.ToString("D"), "restored"));
            }
            catch (Exception ex) when (IsRecycleBinNotEnabledException(ex))
            {
                if (!request.AllowCreateFallback)
                {
                    throw new RestoreRequiresConfirmationException(
                        $"Recycle Bin is not enabled for entity {request.EntityLogicalName}. A new record will be created from audit details. Continue?");
                }

                if (!request.AuditId.HasValue || request.AuditId.Value == Guid.Empty)
                {
                    throw new InvalidOperationException("AuditId is required to create a new record when Recycle Bin restore is unavailable.");
                }

                var createdId = CreateRecordFromAudit(connection, request.EntityLogicalName, request.AuditId.Value, cancellationToken);
                return Task.FromResult(new RestoreResultData(request.EntityLogicalName, createdId.ToString("D"), "created"));
            }
        }

        private static Guid CreateRecordFromAudit(ServiceClient connection, string entityLogicalName, Guid auditId, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var response = (RetrieveAuditDetailsResponse)connection.Execute(new RetrieveAuditDetailsRequest { AuditId = auditId });
            if (response.AuditDetail is not AttributeAuditDetail attributeDetail || attributeDetail.OldValue is null)
            {
                throw new InvalidOperationException("Unable to create a new record: audit details do not include old attribute values.");
            }

            var oldEntity = attributeDetail.OldValue;
            var createableAttributes = GetCreatableAttributes(connection, entityLogicalName, out var primaryIdAttribute);
            var createEntity = new Entity(entityLogicalName);

            foreach (var kvp in oldEntity.Attributes)
            {
                if (string.IsNullOrWhiteSpace(kvp.Key))
                {
                    continue;
                }

                if (!createableAttributes.Contains(kvp.Key))
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(primaryIdAttribute)
                    && kvp.Key.Equals(primaryIdAttribute, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                createEntity[kvp.Key] = kvp.Value;
            }

            if (createEntity.Attributes.Count == 0)
            {
                throw new InvalidOperationException("Unable to create a new record: no creatable attributes were available from audit details.");
            }

            return connection.Create(createEntity);
        }

        private static HashSet<string> GetCreatableAttributes(ServiceClient connection, string entityLogicalName, out string? primaryIdAttribute)
        {
            var request = new RetrieveEntityRequest
            {
                LogicalName = entityLogicalName,
                EntityFilters = EntityFilters.Entity | EntityFilters.Attributes,
                RetrieveAsIfPublished = true
            };

            var response = (RetrieveEntityResponse)connection.Execute(request);
            var metadata = response.EntityMetadata;
            primaryIdAttribute = metadata?.PrimaryIdAttribute;

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var attribute in metadata?.Attributes ?? [])
            {
                if (attribute is null || string.IsNullOrWhiteSpace(attribute.LogicalName))
                {
                    continue;
                }

                if (attribute.IsValidForCreate.GetValueOrDefault())
                {
                    set.Add(attribute.LogicalName);
                }
            }

            return set;
        }

        private static bool IsRecycleBinNotEnabledException(Exception exception)
        {
            if (exception.Message.Contains("RecycleBin is not enabled", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return exception.InnerException is not null && IsRecycleBinNotEnabledException(exception.InnerException);
        }

        private static int? TryGetDefaultStatusCodeForState(ServiceClient connection, string entityLogicalName, int stateCode)
        {
            var request = new RetrieveAttributeRequest
            {
                EntityLogicalName = entityLogicalName,
                LogicalName = "statuscode",
                RetrieveAsIfPublished = true
            };

            var response = (RetrieveAttributeResponse)connection.Execute(request);
            if (response.AttributeMetadata is not StatusAttributeMetadata statusMetadata || statusMetadata.OptionSet?.Options is null)
            {
                return null;
            }

            var options = statusMetadata.OptionSet.Options
                .OfType<StatusOptionMetadata>()
                .Where(option => option.Value.HasValue && option.State == stateCode)
                .ToArray();

            if (options.Length == 0)
            {
                return null;
            }

            if (statusMetadata.DefaultFormValue.HasValue)
            {
                var defaultValue = statusMetadata.DefaultFormValue.Value;
                if (options.Any(option => option.Value == defaultValue))
                {
                    return defaultValue;
                }
            }

            return options[0].Value;
        }

        private static FastSearchQuery SanitizeSelectedColumnsForAudit(FastSearchQuery query)
        {
            if (!query.EntityLogicalName.Equals("audit", StringComparison.OrdinalIgnoreCase))
            {
                return query;
            }

            var selectedColumns = query.SelectedColumns
                .Where(column => !column.AttributeName.Equals("changedata", StringComparison.OrdinalIgnoreCase))
                .ToArray();

            if (selectedColumns.Length == query.SelectedColumns.Count)
            {
                return query;
            }

            return query with { SelectedColumns = selectedColumns };
        }

        private static IReadOnlyList<AuditAttributeChange> BuildAttributeChanges(AttributeAuditDetail detail)
        {
            var oldValue = detail.OldValue;
            var newValue = detail.NewValue;
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (oldValue is not null)
            {
                foreach (var key in oldValue.Attributes.Keys)
                {
                    keys.Add(key);
                }
            }

            if (newValue is not null)
            {
                foreach (var key in newValue.Attributes.Keys)
                {
                    keys.Add(key);
                }
            }

            var result = new List<AuditAttributeChange>(keys.Count);
            foreach (var key in keys.OrderBy(value => value, StringComparer.OrdinalIgnoreCase))
            {
                object? oldRaw = null;
                object? newRaw = null;
                oldValue?.Attributes.TryGetValue(key, out oldRaw);
                newValue?.Attributes.TryGetValue(key, out newRaw);

                var oldText = FormatAuditValue(oldValue, key, oldRaw);
                var newText = FormatAuditValue(newValue, key, newRaw);
                result.Add(new AuditAttributeChange(key, oldText, newText));
            }

            return result;
        }

        private static string GetRawValueForAudit(object? value)
        {
            return value switch
            {
                null => string.Empty,
                OptionSetValue option => option.Value.ToString(CultureInfo.InvariantCulture),
                EntityReference reference => reference.Id.ToString("D", CultureInfo.InvariantCulture),
                AliasedValue aliased => GetRawValueForAudit(aliased.Value),
                _ => string.Empty
            };
        }

        private static string FormatAuditValue(Entity? source, string attributeName, object? value)
        {
            string? formattedValue = null;
            var hasFormattedValue = source is not null
                && source.FormattedValues.TryGetValue(attributeName, out formattedValue)
                && !string.IsNullOrWhiteSpace(formattedValue);

            if (hasFormattedValue)
            {
                var rawValue = GetRawValueForAudit(value);
                if (!string.IsNullOrEmpty(rawValue) && !string.Equals(rawValue, formattedValue, StringComparison.OrdinalIgnoreCase))
                {
                    return $"{formattedValue} | {rawValue}";
                }

                return formattedValue!;
            }

            return value switch
            {
                null => "<null>",
                string text => text,
                bool boolValue => boolValue ? "true" : "false",
                DateTime dateTime => dateTime.ToString("u", CultureInfo.InvariantCulture),
                Guid guid => guid.ToString("D"),
                OptionSetValue option => option.Value.ToString(CultureInfo.InvariantCulture),
                EntityReference reference => string.IsNullOrWhiteSpace(reference.Name)
                    ? $"{reference.LogicalName}:{reference.Id:D}"
                    : $"{reference.Name} | {reference.Id:D}",
                Money money => money.Value.ToString("0.################", CultureInfo.InvariantCulture),
                OptionSetValueCollection options => string.Join(", ", options.Select(item => item.Value.ToString(CultureInfo.InvariantCulture))),
                AliasedValue aliased => FormatAuditValue(source, attributeName, aliased.Value),
                _ => value.ToString() ?? string.Empty
            };
        }
        private static AuditRowData MapAuditRow(Entity entity)
        {
            var createdOn = entity.GetAttributeValue<DateTime?>("createdon");
            var operationCode = TryReadOptionSetValue(entity, "operation");
            var actionCode = TryReadOptionSetValue(entity, "action");

            var objectRef = entity.GetAttributeValue<EntityReference>("objectid");
            var userRef = entity.GetAttributeValue<EntityReference>("userid");
            var operationLabel = entity.FormattedValues.TryGetValue("operation", out var operationText) && !string.IsNullOrWhiteSpace(operationText)
                ? operationText
                : operationCode.HasValue ? $"Operation {operationCode.Value.ToString(CultureInfo.InvariantCulture)}" : "Unknown";

            var actionLabel = entity.FormattedValues.TryGetValue("action", out var actionText) && !string.IsNullOrWhiteSpace(actionText)
                ? actionText
                : actionCode?.ToString(CultureInfo.InvariantCulture);

            var objectTypeCode = TryReadObjectTypeCode(entity);
            var objectTypeDisplay = entity.FormattedValues.TryGetValue("objecttypecode", out var objectTypeText) ? objectTypeText : null;
            var entityLogicalName = entity.Attributes.TryGetValue("objecttypecode", out var rawType) && rawType is string textType ? textType : null;

            var recordId = objectRef?.Id;
            var userId = userRef?.Id;
            var summary = BuildSummary(operationLabel, actionLabel, entity.GetAttributeValue<string>("attributemask"), entity.GetAttributeValue<string>("changedata"));
            var values = BuildAuditRowValues(entity);

            return new AuditRowData(
                entity.Id,
                createdOn,
                operationCode,
                operationLabel,
                actionCode,
                actionLabel,
                entityLogicalName,
                objectTypeCode,
                objectTypeDisplay,
                recordId,
                objectRef?.Name,
                userId,
                userRef?.Name,
                entity.GetAttributeValue<Guid?>("transactionid"),
                summary,
                values);
        }

        private static IReadOnlyDictionary<string, string> BuildAuditRowValues(Entity entity)
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var attribute in entity.Attributes.OrderBy(item => item.Key, StringComparer.OrdinalIgnoreCase))
            {
                values[attribute.Key] = FormatAuditValue(entity, attribute.Key, attribute.Value);
            }

            return values;
        }

        private static string BuildSummary(string operationLabel, string? actionLabel, string? attributeMask, string? changedData)
        {
            if (!string.IsNullOrWhiteSpace(attributeMask))
            {
                var fieldCount = attributeMask
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Length;
                if (fieldCount > 0)
                {
                    return $"{operationLabel}: {fieldCount.ToString(CultureInfo.InvariantCulture)} field(s) changed.";
                }
            }

            if (!string.IsNullOrWhiteSpace(changedData))
            {
                var snippet = changedData.Length > 120 ? $"{changedData[..120]}..." : changedData;
                return $"{operationLabel}: {snippet}";
            }

            return string.IsNullOrWhiteSpace(actionLabel) ? operationLabel : $"{operationLabel} ({actionLabel})";
        }

        private static int? TryReadObjectTypeCode(Entity entity)
        {
            if (!entity.Attributes.TryGetValue("objecttypecode", out var value) || value is null)
            {
                return null;
            }

            return value switch
            {
                int intValue => intValue,
                OptionSetValue optionSetValue => optionSetValue.Value,
                string text when int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) => parsed,
                _ => null
            };
        }

        private static int? TryReadOptionSetValue(Entity entity, string attributeName)
        {
            if (!entity.Attributes.TryGetValue(attributeName, out var value) || value is null)
            {
                return null;
            }

            return value switch
            {
                OptionSetValue optionSetValue => optionSetValue.Value,
                int intValue => intValue,
                _ => null
            };
        }
    }

    public OpenAuditHistoryViewerCommand()
        : this(new BrowserAuditHistoryViewerUiRunner(new DefaultUrlLauncher(), new DefaultAuditHistoryProvider(new DataverseFastSearchOperations())))
    {
    }

    public OpenAuditHistoryViewerCommand(IAuditHistoryViewerUiRunner uiRunner)
    {
        this.uiRunner = uiRunner ?? throw new ArgumentNullException(nameof(uiRunner));
    }

    public string Name => "Open-AuditHistoryViewer";
    public string Description => "Opens an audit history UI with query results on the left and record history on the right.";
    public string Usage => "Usage: Open-AuditHistoryViewer";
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
        if (exception is ObjectDisposedException or IOException)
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

    public sealed record AuditSearchRequestData(
        string? QueryText,
        int PageNumber,
        int PageSize,
        string? PagingCookie);

    public sealed record AuditPageData(
        IReadOnlyList<SearchRowData> Rows,
        int PageNumber,
        int PageSize,
        bool MoreRecords,
        string? NextPagingCookie);

    public sealed record SearchRowData(
        string RecordId,
        string EntityLogicalName,
        IReadOnlyDictionary<string, string> Values);

    public sealed record AuditHistoryRequestData(
        Guid RecordId,
        string? EntityLogicalName);

    public sealed record AuditRestoreRequestData(
        string EntityLogicalName,
        Guid RecordId,
        Guid? AuditId,
        bool AllowCreateFallback);

    public sealed record AuditHistoryData(
        IReadOnlyList<AuditRowData> Rows,
        bool MoreRecords);

    public sealed record AuditDetailData(
        Guid AuditId,
        string DetailType,
        IReadOnlyList<AuditAttributeChange> Changes,
        string Summary);

    public sealed record AuditAttributeChange(string AttributeLogicalName, string OldValue, string NewValue);

    public sealed record AuditRowData(
        Guid AuditId,
        DateTime? CreatedOnUtc,
        int? OperationCode,
        string OperationLabel,
        int? ActionCode,
        string? ActionLabel,
        string? EntityLogicalName,
        int? ObjectTypeCode,
        string? ObjectTypeDisplay,
        Guid? RecordId,
        string? RecordName,
        Guid? UserId,
        string? UserName,
        Guid? TransactionId,
        string Summary,
        IReadOnlyDictionary<string, string> Values);

    public sealed record RestoreResultData(
        string EntityLogicalName,
        string RecordId,
        string Outcome);

    private sealed class RestoreRequiresConfirmationException(string message) : InvalidOperationException(message);
}
