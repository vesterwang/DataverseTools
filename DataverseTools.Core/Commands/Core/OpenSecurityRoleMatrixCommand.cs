using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using Microsoft.Xrm.Sdk.Query;
using System.Collections;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenSecurityRoleMatrixCommand : IToolCommand
{
    private readonly ISecurityRoleMatrixUiRunner uiRunner;

    public interface ISecurityRoleMatrixUiRunner
    {
        Task<int> RunAsync(
            TextWriter output,
            ServiceClient connection,
            string environmentName,
            string? environmentUrl,
            CancellationToken cancellationToken);
    }

    public interface ISecurityRoleMatrixProvider
    {
        Task<IReadOnlyList<SolutionOption>> GetSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken);
        Task<SecurityRoleMatrixData> BuildAsync(ServiceClient connection, string solutionUniqueName, string? environmentId, CancellationToken cancellationToken);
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

    private sealed class BrowserSecurityRoleMatrixUiRunner(
        IUrlLauncher launcher,
        ISecurityRoleMatrixProvider matrixProvider) : ISecurityRoleMatrixUiRunner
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
                await output.WriteLineAsync($"Unable to open Security Role Matrix UI automatically: {ex.Message}");
                await output.WriteLineAsync($"Open this URL manually: {baseUrl}");
            }

            await output.WriteLineAsync($"Security Role Matrix UI opened: {baseUrl}");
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
                    matrixProvider,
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
            ISecurityRoleMatrixProvider matrixProvider,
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
                && path.Equals("/api/matrix", StringComparison.OrdinalIgnoreCase))
            {
                var solutionUniqueName = context.Request.QueryString["solution"];
                if (string.IsNullOrWhiteSpace(solutionUniqueName))
                {
                    await TryWriteJsonAsync(context.Response, SecurityRoleMatrixResponse.Failed("Query parameter 'solution' is required."), HttpStatusCode.BadRequest);
                    return false;
                }

                try
                {
                    var matrix = await matrixProvider.BuildAsync(connection, solutionUniqueName, environmentId, cancellationToken);
                    await TryWriteJsonAsync(context.Response, SecurityRoleMatrixResponse.Succeeded(matrix), HttpStatusCode.OK);
                }
                catch (Exception ex)
                {
                    if (!IsResponseWriteException(ex))
                    {
                        await TryWriteJsonAsync(context.Response, SecurityRoleMatrixResponse.Failed(ex.Message), HttpStatusCode.OK);
                    }
                }

                return false;
            }

            if (context.Request.HttpMethod.Equals("GET", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/solutions", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    var solutions = await matrixProvider.GetSolutionsAsync(connection, cancellationToken);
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

            if (context.Request.HttpMethod.Equals("POST", StringComparison.OrdinalIgnoreCase)
                && path.Equals("/api/shutdown", StringComparison.OrdinalIgnoreCase))
            {
                await TryWriteJsonAsync(context.Response, new { success = true }, HttpStatusCode.OK);
                return true;
            }

            await TryWriteTextAsync(context.Response, "Not found", "text/plain; charset=utf-8", HttpStatusCode.NotFound);
            return false;
        }

        private static string BuildHtml(string environmentName, string? environmentUrl)
        {
            var encodedEnvironmentName = WebUtility.HtmlEncode(environmentName);
            var encodedEnvironmentUrl = WebUtility.HtmlEncode(environmentUrl ?? string.Empty);
            var environmentInfoHtml = string.IsNullOrWhiteSpace(environmentUrl)
                ? $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <em>&lt;url unavailable&gt;</em>"
                : $"Environment: <strong>{encodedEnvironmentName}</strong> | URL: <a href=\"{encodedEnvironmentUrl}\" target=\"_blank\" rel=\"noopener\">{encodedEnvironmentUrl}</a>";

            return HtmlTemplateRenderer.Render("SecurityRoleMatrixTemplate.html")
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

            var match = Regex.Match(url, @"(?i)/(?:environments|e)/([^/?#]+)");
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

        private sealed record SecurityRoleMatrixResponse(
            bool Success,
            string? Error,
            SecurityRoleMatrixData? Data)
        {
            public static SecurityRoleMatrixResponse Succeeded(SecurityRoleMatrixData data)
            {
                return new SecurityRoleMatrixResponse(true, null, data);
            }

            public static SecurityRoleMatrixResponse Failed(string error)
            {
                return new SecurityRoleMatrixResponse(false, error, null);
            }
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
    }

    private sealed class DefaultSecurityRoleMatrixProvider : ISecurityRoleMatrixProvider
    {
        private static readonly string[] TaskPrefixes =
        [
            "AppendTo",
            "ChangeAccess",
            "ViewAuditHistory",
            "Unshare",
            "Assign",
            "Append",
            "Create",
            "Delete",
            "Export",
            "Import",
            "Read",
            "Share",
            "Write",
            "Activate",
            "Deactivate",
            "Execute",
            "Merge",
            "Send",
            "Workflow"
        ];

        public Task<IReadOnlyList<SolutionOption>> GetSolutionsAsync(ServiceClient connection, CancellationToken cancellationToken)
        {
            var query = new QueryExpression("solution")
            {
                ColumnSet = new ColumnSet("solutionid", "uniquename", "friendlyname"),
                Criteria = new FilterExpression(LogicalOperator.And)
                {
                    Conditions =
                    {
                        new ConditionExpression("ismanaged", ConditionOperator.Equal, false)
                    }
                }
            };
            query.Orders.Add(new OrderExpression("friendlyname", OrderType.Ascending));
            query.Orders.Add(new OrderExpression("uniquename", OrderType.Ascending));

            var results = connection.RetrieveMultiple(query);
            var solutions = results.Entities
                .Select(entity => new SolutionOption(
                    entity.GetAttributeValue<Guid?>("solutionid") ?? Guid.Empty,
                    entity.GetAttributeValue<string>("uniquename") ?? string.Empty,
                    entity.GetAttributeValue<string>("friendlyname") ?? string.Empty))
                .Where(solution => solution.SolutionId != Guid.Empty && !string.IsNullOrWhiteSpace(solution.UniqueName))
                .OrderBy(solution => string.IsNullOrWhiteSpace(solution.FriendlyName) ? solution.UniqueName : solution.FriendlyName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(solution => solution.UniqueName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            return Task.FromResult<IReadOnlyList<SolutionOption>>(solutions);
        }

        public Task<SecurityRoleMatrixData> BuildAsync(ServiceClient connection, string solutionUniqueName, string? environmentId, CancellationToken cancellationToken)
        {
            var solution = RetrieveSolutionByUniqueName(connection, solutionUniqueName);
            if (solution is null)
            {
                throw new InvalidOperationException($"Solution '{solutionUniqueName}' was not found.");
            }

            var roleIds = RetrieveRoleIdsForSolution(connection, solution.SolutionId, cancellationToken);
            if (roleIds.Count == 0)
            {
                return Task.FromResult(new SecurityRoleMatrixData([], []));
            }

            var roles = RetrieveRolesByIds(connection, roleIds, cancellationToken);
            if (roles.Count == 0)
            {
                return Task.FromResult(new SecurityRoleMatrixData([], []));
            }

            var roleEntries = roles
                .Select(role => new RoleHeader(role.RoleId, role.RoleName, BuildPowerAppsRoleUrl(environmentId, solution.SolutionId, role.RoleId)))
                .OrderBy(role => role.RoleName, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var rolePrivilegesByRole = new Dictionary<Guid, List<RolePrivilegeEntry>>();
            var allPrivilegeIds = new HashSet<Guid>();
            var tableNameLookup = BuildTableNameLookup(connection, cancellationToken);

            foreach (var role in roles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var rolePrivileges = RetrieveRolePrivileges(connection, role.RoleId);
                rolePrivilegesByRole[role.RoleId] = rolePrivileges.ToList();
                foreach (var privilege in rolePrivileges)
                {
                    allPrivilegeIds.Add(privilege.PrivilegeId);
                }
            }

            var privilegeNameById = RetrievePrivilegeNames(connection, allPrivilegeIds, cancellationToken);

            var matrixRows = new Dictionary<string, MatrixRowAccumulator>(StringComparer.OrdinalIgnoreCase);
            foreach (var role in roles)
            {
                if (!rolePrivilegesByRole.TryGetValue(role.RoleId, out var rolePrivileges))
                {
                    continue;
                }

                foreach (var rolePrivilege in rolePrivileges)
                {
                    if (!privilegeNameById.TryGetValue(rolePrivilege.PrivilegeId, out var privilegeName))
                    {
                        continue;
                    }

                    var parsed = ParsePrivilegeName(privilegeName);
                    var tableIdentity = ResolveTableIdentity(parsed.Table, tableNameLookup);
                    var rowKey = $"{tableIdentity.LogicalName}|{parsed.Task}";
                    if (!matrixRows.TryGetValue(rowKey, out var accumulator))
                    {
                        accumulator = new MatrixRowAccumulator(tableIdentity.LogicalName, tableIdentity.DisplayName, parsed.Task);
                        matrixRows[rowKey] = accumulator;
                    }

                    accumulator.SetDepth(role.RoleId, rolePrivilege.DepthMask);
                }
            }

            var rows = matrixRows.Values
                .OrderBy(row => row.TableDisplayName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(row => row.Task, StringComparer.OrdinalIgnoreCase)
                .Select(row => row.ToResponse(roleEntries))
                .ToArray();

            return Task.FromResult(new SecurityRoleMatrixData(roleEntries, rows));
        }

        private static string? BuildPowerAppsRoleUrl(string? environmentId, Guid solutionId, Guid roleId)
        {
            if (string.IsNullOrWhiteSpace(environmentId) || solutionId == Guid.Empty || roleId == Guid.Empty)
            {
                return null;
            }

            return $"https://make.powerapps.com/e/{Uri.EscapeDataString(environmentId)}/s/{solutionId:D}/securityRoles/{roleId:D}/roleEditor";
        }

        private static Dictionary<string, TableIdentity> BuildTableNameLookup(ServiceClient connection, CancellationToken cancellationToken)
        {
            var lookup = new Dictionary<string, TableIdentity>(StringComparer.OrdinalIgnoreCase);

            var response = (RetrieveAllEntitiesResponse)connection.Execute(new RetrieveAllEntitiesRequest
            {
                EntityFilters = EntityFilters.Entity,
                RetrieveAsIfPublished = true
            });

            foreach (var entity in response.EntityMetadata ?? [])
            {
                cancellationToken.ThrowIfCancellationRequested();
                var logicalName = entity.LogicalName;
                if (string.IsNullOrWhiteSpace(logicalName))
                {
                    continue;
                }

                var displayName = entity.DisplayName?.UserLocalizedLabel?.Label?.Trim();
                if (string.IsNullOrWhiteSpace(displayName))
                {
                    displayName = logicalName;
                }

                var identity = new TableIdentity(logicalName, displayName!);
                AddLookupEntry(lookup, logicalName, identity);
                AddLookupEntry(lookup, entity.SchemaName, identity);
                AddLookupEntry(lookup, displayName, identity);
            }

            return lookup;
        }

        private static void AddLookupEntry(Dictionary<string, TableIdentity> lookup, string? key, TableIdentity identity)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                return;
            }

            lookup[key] = identity;
        }

        private static TableIdentity ResolveTableIdentity(string parsedTableName, IReadOnlyDictionary<string, TableIdentity> lookup)
        {
            if (string.IsNullOrWhiteSpace(parsedTableName))
            {
                return new TableIdentity("general", "General");
            }

            if (lookup.TryGetValue(parsedTableName, out var direct))
            {
                return direct;
            }

            var lowerFirst = ToLowerFirst(parsedTableName);
            if (lookup.TryGetValue(lowerFirst, out var lowerFirstMatch))
            {
                return lowerFirstMatch;
            }

            return new TableIdentity(lowerFirst, parsedTableName);
        }

        private static string ToLowerFirst(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return value;
            }

            if (!char.IsLetter(value[0]) || char.IsLower(value[0]))
            {
                return value;
            }

            return char.ToLowerInvariant(value[0]) + value[1..];
        }

        private static SolutionOption? RetrieveSolutionByUniqueName(ServiceClient connection, string solutionUniqueName)
        {
            if (string.IsNullOrWhiteSpace(solutionUniqueName))
            {
                return null;
            }

            var query = new QueryExpression("solution")
            {
                ColumnSet = new ColumnSet("solutionid", "uniquename", "friendlyname"),
                TopCount = 1,
                Criteria = new FilterExpression(LogicalOperator.And)
                {
                    Conditions =
                    {
                        new ConditionExpression("uniquename", ConditionOperator.Equal, solutionUniqueName)
                    }
                }
            };

            var entity = connection.RetrieveMultiple(query).Entities.FirstOrDefault();
            if (entity is null)
            {
                return null;
            }

            var solutionId = entity.GetAttributeValue<Guid?>("solutionid") ?? Guid.Empty;
            var uniqueName = entity.GetAttributeValue<string>("uniquename") ?? string.Empty;
            var friendlyName = entity.GetAttributeValue<string>("friendlyname") ?? string.Empty;
            if (solutionId == Guid.Empty || string.IsNullOrWhiteSpace(uniqueName))
            {
                return null;
            }

            return new SolutionOption(solutionId, uniqueName, friendlyName);
        }

        private static IReadOnlyCollection<Guid> RetrieveRoleIdsForSolution(ServiceClient connection, Guid solutionId, CancellationToken cancellationToken)
        {
            // solutioncomponent component type 20 represents Security Role.
            const int securityRoleComponentType = 20;
            var roleIds = new HashSet<Guid>();
            var pageNumber = 1;
            string? pagingCookie = null;

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var query = new QueryExpression("solutioncomponent")
                {
                    ColumnSet = new ColumnSet("objectid"),
                    PageInfo = new PagingInfo
                    {
                        PageNumber = pageNumber,
                        Count = 5000,
                        PagingCookie = pagingCookie
                    },
                    Criteria = new FilterExpression(LogicalOperator.And)
                    {
                        Conditions =
                        {
                            new ConditionExpression("solutionid", ConditionOperator.Equal, solutionId),
                            new ConditionExpression("componenttype", ConditionOperator.Equal, securityRoleComponentType)
                        }
                    }
                };

                var response = connection.RetrieveMultiple(query);
                foreach (var entity in response.Entities)
                {
                    var roleId = entity.GetAttributeValue<Guid?>("objectid");
                    if (roleId is Guid validRoleId && validRoleId != Guid.Empty)
                    {
                        roleIds.Add(validRoleId);
                    }
                }

                if (!response.MoreRecords)
                {
                    break;
                }

                pageNumber++;
                pagingCookie = response.PagingCookie;
            }

            return roleIds;
        }

        private static IReadOnlyList<RoleDefinition> RetrieveRolesByIds(ServiceClient connection, IReadOnlyCollection<Guid> roleIds, CancellationToken cancellationToken)
        {
            if (roleIds.Count == 0)
            {
                return [];
            }

            var roles = new List<RoleDefinition>();
            foreach (var batch in Chunk(roleIds, 400))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var query = new QueryExpression("role")
                {
                    ColumnSet = new ColumnSet("roleid", "name"),
                    Criteria = new FilterExpression(LogicalOperator.And)
                    {
                        Conditions =
                        {
                            new ConditionExpression("roleid", ConditionOperator.In, batch.Cast<object>().ToArray())
                        }
                    }
                };

                query.Orders.Add(new OrderExpression("name", OrderType.Ascending));
                var response = connection.RetrieveMultiple(query);
                foreach (var entity in response.Entities)
                {
                    var roleId = entity.GetAttributeValue<Guid?>("roleid");
                    var roleName = entity.GetAttributeValue<string>("name");
                    if (roleId is null || string.IsNullOrWhiteSpace(roleName))
                    {
                        continue;
                    }

                    roles.Add(new RoleDefinition(roleId.Value, roleName));
                }
            }

            return roles;
        }

        private static IReadOnlyList<RolePrivilegeEntry> RetrieveRolePrivileges(ServiceClient connection, Guid roleId)
        {
            var request = new OrganizationRequest("RetrieveRolePrivilegesRole");
            request.Parameters["RoleId"] = roleId;
            var response = connection.Execute(request);
            if (!response.Results.TryGetValue("RolePrivileges", out var privilegesValue) || privilegesValue is null)
            {
                return [];
            }

            if (privilegesValue is not IEnumerable enumerable)
            {
                return [];
            }

            var rolePrivileges = new List<RolePrivilegeEntry>();
            foreach (var item in enumerable)
            {
                if (item is null)
                {
                    continue;
                }

                var itemType = item.GetType();
                var privilegeIdProperty = itemType.GetProperty("PrivilegeId");
                var depthProperty = itemType.GetProperty("Depth");
                if (privilegeIdProperty is null || depthProperty is null)
                {
                    continue;
                }

                var privilegeIdValue = privilegeIdProperty.GetValue(item);
                var depthValue = depthProperty.GetValue(item);
                if (privilegeIdValue is not Guid privilegeId)
                {
                    continue;
                }

                var depthMask = Convert.ToInt32(depthValue);
                rolePrivileges.Add(new RolePrivilegeEntry(privilegeId, depthMask));
            }

            return rolePrivileges;
        }

        private static Dictionary<Guid, string> RetrievePrivilegeNames(
            ServiceClient connection,
            IReadOnlyCollection<Guid> privilegeIds,
            CancellationToken cancellationToken)
        {
            var result = new Dictionary<Guid, string>();
            if (privilegeIds.Count == 0)
            {
                return result;
            }

            foreach (var batch in Chunk(privilegeIds, 400))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var query = new QueryExpression("privilege")
                {
                    ColumnSet = new ColumnSet("privilegeid", "name"),
                    Criteria = new FilterExpression(LogicalOperator.And)
                    {
                        Conditions =
                        {
                            new ConditionExpression("privilegeid", ConditionOperator.In, batch.Cast<object>().ToArray())
                        }
                    }
                };

                var response = connection.RetrieveMultiple(query);
                foreach (var entity in response.Entities)
                {
                    var privilegeId = entity.GetAttributeValue<Guid?>("privilegeid");
                    var name = entity.GetAttributeValue<string>("name");
                    if (privilegeId is null || string.IsNullOrWhiteSpace(name))
                    {
                        continue;
                    }

                    result[privilegeId.Value] = name;
                }
            }

            return result;
        }

        private static IEnumerable<IReadOnlyCollection<Guid>> Chunk(IReadOnlyCollection<Guid> source, int size)
        {
            var bucket = new List<Guid>(size);
            foreach (var value in source)
            {
                bucket.Add(value);
                if (bucket.Count >= size)
                {
                    yield return bucket.ToArray();
                    bucket.Clear();
                }
            }

            if (bucket.Count > 0)
            {
                yield return bucket.ToArray();
            }
        }

        private static (string Table, string Task) ParsePrivilegeName(string privilegeName)
        {
            if (string.IsNullOrWhiteSpace(privilegeName))
            {
                return ("General", "Other");
            }

            var normalized = privilegeName.StartsWith("prv", StringComparison.OrdinalIgnoreCase)
                ? privilegeName[3..]
                : privilegeName;

            foreach (var prefix in TaskPrefixes)
            {
                if (!normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var table = normalized[prefix.Length..];
                return (string.IsNullOrWhiteSpace(table) ? "General" : table, prefix);
            }

            return (normalized, "Other");
        }

        private sealed class MatrixRowAccumulator(string tableLogicalName, string tableDisplayName, string task)
        {
            private readonly Dictionary<Guid, int> depthByRole = new();

            public string TableLogicalName { get; } = tableLogicalName;
            public string TableDisplayName { get; } = tableDisplayName;
            public string Task { get; } = task;

            public void SetDepth(Guid roleId, int depthMask)
            {
                if (depthByRole.TryGetValue(roleId, out var existingDepth))
                {
                    if (GetDepthRank(depthMask) > GetDepthRank(existingDepth))
                    {
                        depthByRole[roleId] = depthMask;
                    }

                    return;
                }

                depthByRole[roleId] = depthMask;
            }

            public MatrixRow ToResponse(IReadOnlyList<RoleHeader> roles)
            {
                var depths = roles
                    .Select(role => depthByRole.TryGetValue(role.RoleId, out var depth) ? ToDepthLabel(depth) : "None")
                    .ToArray();

                return new MatrixRow(
                    TableLogicalName,
                    TableDisplayName,
                    Task,
                    depths,
                    depths.Count(value => !value.Equals("None", StringComparison.OrdinalIgnoreCase)));
            }

            private static int GetDepthRank(int depthMask)
            {
                return depthMask switch
                {
                    4 => 4, // Organization
                    3 => 3, // Parent: Child Business Units
                    2 => 2, // Business Unit
                    1 => 1, // User
                    _ => 0  // None/unknown
                };
            }

            private static string ToDepthLabel(int depthMask)
            {
                return depthMask switch
                {
                    4 => "Organization",
                    3 => "Parent: Child Business Units",
                    2 => "Business Unit",
                    1 => "User",
                    _ => "None"
                };
            }
        }

        private sealed record RoleDefinition(Guid RoleId, string RoleName);
        private sealed record RolePrivilegeEntry(Guid PrivilegeId, int DepthMask);
        private sealed record TableIdentity(string LogicalName, string DisplayName);
    }

    public OpenSecurityRoleMatrixCommand()
        : this(new BrowserSecurityRoleMatrixUiRunner(new DefaultUrlLauncher(), new DefaultSecurityRoleMatrixProvider()))
    {
    }

    public OpenSecurityRoleMatrixCommand(ISecurityRoleMatrixUiRunner uiRunner)
    {
        this.uiRunner = uiRunner ?? throw new ArgumentNullException(nameof(uiRunner));
    }

    public string Name => "Open-SecurityRoleMatrix";
    public string Description => "Builds a matrix of security role privileges by table and task for audit reviews.";
    public string Usage => "Usage: Open-SecurityRoleMatrix";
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

    public sealed record SecurityRoleMatrixData(
        IReadOnlyList<RoleHeader> Roles,
        IReadOnlyList<MatrixRow> Rows);

    public sealed record RoleHeader(Guid RoleId, string RoleName, string? PowerAppsUrl);

    public sealed record MatrixRow(
        string TableLogicalName,
        string TableDisplayName,
        string Task,
        IReadOnlyList<string> Depths,
        int AssignedRoleCount);

    public sealed record SolutionOption(
        Guid SolutionId,
        string UniqueName,
        string FriendlyName);
}

