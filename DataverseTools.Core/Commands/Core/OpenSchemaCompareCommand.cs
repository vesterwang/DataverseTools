using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.PowerPlatform.Dataverse.Client.Utils;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Metadata;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.ServiceModel;
using System.Text;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Core;

public sealed class OpenSchemaCompareCommand : IToolCommand, IArgumentValueCompletionProvider
{
    private readonly ISchemaCompareUiRunner uiRunner;

    public OpenSchemaCompareCommand() : this(new BrowserSchemaCompareUiRunner()) { }

    public OpenSchemaCompareCommand(ISchemaCompareUiRunner uiRunner) => this.uiRunner = uiRunner;

    public string Name => "Open-SchemaCompare";
    public string Description => "Opens a browser to compare Dataverse table schemas across two environments.";
    public string Usage => "Usage: Open-SchemaCompare -Env1 <name> -Env2 <name>";
    public bool RequiresActiveEnvironment => false;
    public bool SuppressProgressIndicator => true;

    [CommandArgument("Env1", Required = true)]
    [CommandArgument("Env2", Required = true)]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (!arguments.TryGetValue<string>(out var env1, "Env1") || string.IsNullOrWhiteSpace(env1)
            || !arguments.TryGetValue<string>(out var env2, "Env2") || string.IsNullOrWhiteSpace(env2))
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var left = context.GetEnvironmentByName(env1);
        var right = context.GetEnvironmentByName(env2);
        if (left is null || right is null)
        {
            await context.Output.WriteLineAsync($"Environment '{(left is null ? env1 : env2)}' was not found. Use List-Environment.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        if (left.Name.Equals(right.Name, StringComparison.OrdinalIgnoreCase))
        {
            await context.Output.WriteLineAsync("Choose two different environments.");
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        using var leftConnection = await context.CreateConnectionForEnvironmentAsync(left.Name, cancellationToken);
        using var rightConnection = await context.CreateConnectionForEnvironmentAsync(right.Name, cancellationToken);
        return await uiRunner.RunAsync(context.Output, leftConnection, rightConnection, left.Name, right.Name, cancellationToken);
    }

    public IEnumerable<string> GetArgumentValueSuggestions(
        CommandContext context, string argumentName, IReadOnlyDictionary<string, string> assignedArguments, string? prefix)
    {
        return argumentName.Equals("Env1", StringComparison.OrdinalIgnoreCase)
            || argumentName.Equals("Env2", StringComparison.OrdinalIgnoreCase)
            ? context.Configuration.Environments.Select(environment => environment.Name)
            : [];
    }

    public interface ISchemaCompareUiRunner
    {
        Task<int> RunAsync(TextWriter output, ServiceClient left, ServiceClient right,
            string leftName, string rightName, CancellationToken cancellationToken);
    }

    private sealed class BrowserSchemaCompareUiRunner : ISchemaCompareUiRunner
    {
        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

        public async Task<int> RunAsync(TextWriter output, ServiceClient left, ServiceClient right,
            string leftName, string rightName, CancellationToken cancellationToken)
        {
            var leftTables = await GetTablesAsync(left, cancellationToken);
            var rightTables = await GetTablesAsync(right, cancellationToken);
            var html = HtmlTemplateRenderer.Render("SchemaCompareTemplate.html").Replace(
                "{{ENVIRONMENTS_JSON}}",
                JsonSerializer.Serialize(new
                {
                    left = new { name = leftName, tables = leftTables },
                    right = new { name = rightName, tables = rightTables }
                }, JsonOptions),
                StringComparison.Ordinal);

            var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();

            var baseUrl = $"http://127.0.0.1:{port}/";
            var route = $"/{Guid.NewGuid():N}/";
            var url = baseUrl.TrimEnd('/') + route;
            using var listener = new HttpListener();
            listener.Prefixes.Add(baseUrl);
            listener.Start();

            try
            {
                using var process = Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                await output.WriteLineAsync($"Schema comparison UI: {url}");
            }
            catch (Win32Exception exception)
            {
                await output.WriteLineAsync($"Unable to open the browser: {exception.Message}. Open {url} manually.");
            }

            await output.WriteLineAsync("Use Close in the viewer or press Ctrl+C to stop the command.");
            try
            {
                while (true)
                {
                    var request = await listener.GetContextAsync().WaitAsync(cancellationToken);
                    var path = request.Request.Url?.AbsolutePath;
                    using var response = request.Response;
                    try
                    {
                        if (path == route + "shutdown" && request.Request.HttpMethod == "POST")
                        {
                            response.StatusCode = 204;
                            return 0;
                        }

                        if (path == route && request.Request.HttpMethod == "GET")
                        {
                            await WriteAsync(response, html, "text/html; charset=utf-8", 200, cancellationToken);
                        }
                        else if (path == route + "compare" && request.Request.HttpMethod == "GET")
                        {
                            var leftTable = request.Request.QueryString["left"];
                            var rightTable = request.Request.QueryString["right"];
                            if (leftTable is null || rightTable is null
                                || !leftTables.Any(table => table.LogicalName == leftTable)
                                || !rightTables.Any(table => table.LogicalName == rightTable))
                            {
                                await WriteJsonAsync(response, new { error = "Select a table from each environment." }, 400, cancellationToken);
                                continue;
                            }

                            var environment = leftName;
                            MetadataItem[] leftSchema;
                            MetadataItem[] rightSchema;
                            try
                            {
                                leftSchema = await GetSchemaAsync(left, leftTable, cancellationToken);
                                environment = rightName;
                                rightSchema = await GetSchemaAsync(right, rightTable, cancellationToken);
                            }
                            catch (Exception exception) when (exception is DataverseOperationException or CommunicationException
                                or HttpRequestException or TimeoutException)
                            {
                                var error = $"Could not load schema from '{environment}': {exception.Message}";
                                await output.WriteLineAsync(error);
                                await WriteJsonAsync(response, new { error }, 502, cancellationToken);
                                continue;
                            }

                            await WriteJsonAsync(response, new { left = leftSchema, right = rightSchema }, 200, cancellationToken);
                        }
                        else if (path is not null && path.StartsWith(route, StringComparison.Ordinal)
                            && request.Request.HttpMethod == "GET"
                            && HtmlTemplateRenderer.TryGetTemplateAsset(path[route.Length..], out var contentType, out var content))
                        {
                            await WriteAsync(response, content, contentType, 200, cancellationToken);
                        }
                        else
                        {
                            response.StatusCode = 404;
                        }
                    }
                    catch (Exception exception) when (exception is HttpListenerException or IOException)
                    {
                        await output.WriteLineAsync($"Could not send schema comparison response: {exception.Message}");
                    }
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 0;
            }
        }

        private static async Task<TableOption[]> GetTablesAsync(ServiceClient connection, CancellationToken cancellationToken)
        {
            var response = (RetrieveAllEntitiesResponse)await connection.ExecuteAsync(new RetrieveAllEntitiesRequest
            {
                EntityFilters = EntityFilters.Entity,
                RetrieveAsIfPublished = false
            }, cancellationToken);

            return response.EntityMetadata
                .OrderBy(table => table.LogicalName, StringComparer.OrdinalIgnoreCase)
                .Select(table => new TableOption(table.LogicalName, table.DisplayName?.UserLocalizedLabel?.Label))
                .ToArray();
        }

        private static async Task<MetadataItem[]> GetSchemaAsync(ServiceClient connection, string table, CancellationToken cancellationToken)
        {
            var response = (RetrieveEntityResponse)await connection.ExecuteAsync(new RetrieveEntityRequest
            {
                LogicalName = table,
                EntityFilters = EntityFilters.Entity | EntityFilters.Attributes | EntityFilters.Relationships,
                RetrieveAsIfPublished = false
            }, cancellationToken);

            var metadata = response.EntityMetadata;
            var items = new List<MetadataItem>
            {
                new("Table", "Properties", new
                {
                    metadata.LogicalName,
                    metadata.SchemaName,
                    DisplayName = metadata.DisplayName?.UserLocalizedLabel?.Label,
                    metadata.PrimaryIdAttribute,
                    metadata.PrimaryNameAttribute,
                    Ownership = metadata.OwnershipType?.ToString()
                })
            };

            items.AddRange(metadata.Attributes.Select(column => new MetadataItem("Column", column.LogicalName, new
            {
                column.SchemaName,
                DisplayName = column.DisplayName?.UserLocalizedLabel?.Label,
                Type = column.AttributeTypeName?.Value ?? column.AttributeType?.ToString(),
                RequiredLevel = column.RequiredLevel?.Value.ToString(),
                MaxLength = column switch
                {
                    StringAttributeMetadata text => text.MaxLength,
                    MemoAttributeMetadata memo => memo.MaxLength,
                    _ => null
                },
                Targets = column is LookupAttributeMetadata lookup
                    ? lookup.Targets?.Order(StringComparer.Ordinal).ToArray()
                    : null,
                Choices = column is EnumAttributeMetadata choice
                    ? choice.OptionSet?.Options.OrderBy(option => option.Value)
                        .Select(option => new { option.Value, Label = option.Label?.UserLocalizedLabel?.Label }).ToArray()
                    : null
            })));

            items.AddRange((metadata.OneToManyRelationships ?? []).Concat(metadata.ManyToOneRelationships ?? [])
                .DistinctBy(relationship => relationship.SchemaName, StringComparer.OrdinalIgnoreCase)
                .Select(relationship => new MetadataItem("Relationship", relationship.SchemaName, new
                {
                    Type = "One-to-many",
                    relationship.ReferencedEntity,
                    relationship.ReferencedAttribute,
                    relationship.ReferencingEntity,
                    relationship.ReferencingAttribute
                })));
            items.AddRange((metadata.ManyToManyRelationships ?? [])
                .Select(relationship => new MetadataItem("Relationship", relationship.SchemaName, new
                {
                    Type = "Many-to-many",
                    relationship.Entity1LogicalName,
                    relationship.Entity2LogicalName,
                    relationship.IntersectEntityName
                })));
            return items.ToArray();
        }

        private static Task WriteJsonAsync(HttpListenerResponse response, object value, int status, CancellationToken cancellationToken) =>
            WriteAsync(response, JsonSerializer.Serialize(value, JsonOptions), "application/json; charset=utf-8", status, cancellationToken);

        private static async Task WriteAsync(HttpListenerResponse response, string content, string type, int status, CancellationToken cancellationToken)
        {
            var bytes = Encoding.UTF8.GetBytes(content);
            response.StatusCode = status;
            response.ContentType = type;
            response.ContentLength64 = bytes.Length;
            response.Headers["Cache-Control"] = "no-store";
            await response.OutputStream.WriteAsync(bytes, cancellationToken);
        }

        private sealed record TableOption(string LogicalName, string? DisplayName);
        private sealed record MetadataItem(string Category, string Name, object Properties);
    }
}
