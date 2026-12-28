using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands.Templates;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;

namespace DataverseTools.Core.Commands.Solution;

public sealed class OpenSolutionSettingsCommand : IToolCommand
{
    public interface ISolutionCleanupUiRunner
    {
        Task<int> RunAsync(TextWriter output, ServiceClient connection, string environmentName,
            string? environmentUrl, CancellationToken cancellationToken);
    }

    private readonly ISolutionCleanupUiRunner uiRunner;

    public OpenSolutionSettingsCommand() : this(new BrowserSolutionCleanupUiRunner())
    {
    }

    public OpenSolutionSettingsCommand(ISolutionCleanupUiRunner uiRunner)
    {
        this.uiRunner = uiRunner ?? throw new ArgumentNullException(nameof(uiRunner));
    }

    public string Name => "Open-SolutionSettings";
    public string Description => "Reviews solution settings, dependencies, and possible duplicates, and generates deployment settings templates in a browser.";
    public string Usage => "Usage: Open-SolutionSettings";
    public bool SuppressProgressIndicator => true;

    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        if (arguments.Count != 0)
        {
            await context.Output.WriteLineAsync(Usage);
            return 1;
        }

        var environment = context.GetRequiredActiveEnvironment();
        var connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        return await uiRunner.RunAsync(context.Output, connection, environment.Name, environment.GetUrl(), cancellationToken);
    }

    private sealed class BrowserSolutionCleanupUiRunner : ISolutionCleanupUiRunner
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        public async Task<int> RunAsync(TextWriter output, ServiceClient connection, string environmentName,
            string? environmentUrl, CancellationToken cancellationToken)
        {
            var operations = new SolutionCleanupOperations();
            var solutionOperations = new DataverseSolutionCommandOperations();
            var token = Guid.NewGuid().ToString("N");
            using var portProbe = new TcpListener(IPAddress.Loopback, 0);
            portProbe.Start();
            var port = ((IPEndPoint)portProbe.LocalEndpoint).Port;
            portProbe.Stop();
            var baseUrl = $"http://127.0.0.1:{port}/";
            using var listener = new HttpListener();
            listener.Prefixes.Add(baseUrl);
            listener.Start();
            using var registration = cancellationToken.Register(listener.Abort);
            try
            {
                Process.Start(new ProcessStartInfo { FileName = baseUrl, UseShellExecute = true });
            }
            catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
            {
                await output.WriteLineAsync($"Unable to open the browser: {exception.Message}");
            }

            await output.WriteLineAsync($"Solution Settings: {baseUrl}");
            await output.WriteLineAsync("Deletion affects the entire environment. Close the UI or press Ctrl+C to stop.");
            while (!cancellationToken.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await listener.GetContextAsync();
                }
                catch (Exception exception) when (cancellationToken.IsCancellationRequested
                    && exception is HttpListenerException or ObjectDisposedException)
                {
                    break;
                }

                try
                {
                    var path = context.Request.Url?.AbsolutePath ?? "/";
                    if (context.Request.HttpMethod == "GET" && path == "/")
                    {
                        var config = JsonSerializer.Serialize(new { environmentName, environmentUrl, environmentId = connection.EnvironmentId, token }, JsonOptions);
                        var html = HtmlTemplateRenderer.Render("SolutionCleanupTemplate.html")
                            .Replace("{{CONFIG_JSON}}", config, StringComparison.Ordinal);
                        await WriteAsync(context.Response, html, "text/html; charset=utf-8", HttpStatusCode.OK);
                    }
                    else if (context.Request.HttpMethod == "GET"
                        && HtmlTemplateRenderer.TryGetTemplateAsset(path, out var contentType, out var content))
                    {
                        await WriteAsync(context.Response, content, contentType, HttpStatusCode.OK);
                    }
                    else if (context.Request.HttpMethod == "POST" && path == "/api/shutdown"
                        && context.Request.QueryString["token"] == token)
                    {
                        await WriteJsonAsync(context.Response, new { success = true }, HttpStatusCode.OK);
                        break;
                    }
                    else if (context.Request.Headers["X-DVT-Token"] != token)
                    {
                        await WriteJsonAsync(context.Response, new { error = "Invalid session token." }, HttpStatusCode.Forbidden);
                    }
                    else if (context.Request.HttpMethod == "GET" && path == "/api/solutions")
                    {
                        var solutions = await solutionOperations.ListSolutionsAsync(connection, cancellationToken);
                        var options = solutions
                            .Where(solution => solution.IsVisible && !string.IsNullOrWhiteSpace(solution.UniqueName))
                            .Select(solution => new { solution.UniqueName, solution.FriendlyName });
                        await WriteJsonAsync(context.Response, options, HttpStatusCode.OK);
                    }
                    else if (context.Request.HttpMethod == "GET" && path == "/api/deployment-settings")
                    {
                        var solutionUniqueName = context.Request.QueryString["solution"];
                        if (string.IsNullOrWhiteSpace(solutionUniqueName))
                        {
                            await WriteJsonAsync(context.Response, new { error = "Select a solution to generate deployment settings." }, HttpStatusCode.BadRequest);
                            continue;
                        }

                        var settings = operations.GenerateDeploymentSettingsTemplate(connection, solutionUniqueName, cancellationToken);
                        await WriteAsync(context.Response, settings, "application/json; charset=utf-8", HttpStatusCode.OK);
                    }
                    else if (context.Request.HttpMethod == "GET" && path == "/api/review")
                    {
                        var solutionUniqueName = context.Request.QueryString["solution"];
                        if (string.IsNullOrWhiteSpace(solutionUniqueName))
                        {
                            await WriteJsonAsync(context.Response, new { error = "Select a solution to review." }, HttpStatusCode.BadRequest);
                            continue;
                        }

                        var report = operations.Review(connection, solutionUniqueName, cancellationToken);
                        await WriteJsonAsync(context.Response, report, HttpStatusCode.OK);
                    }
                    else if (context.Request.HttpMethod == "POST" && path == "/api/delete")
                    {
                        var request = await JsonSerializer.DeserializeAsync<DeleteRequest>(
                            context.Request.InputStream, JsonOptions, cancellationToken);
                        if (request is null || string.IsNullOrWhiteSpace(request.SolutionUniqueName)
                            || request.Id == Guid.Empty || !request.Confirmed
                            || request.ComponentType is not (SolutionCleanupOperations.EnvironmentVariable or SolutionCleanupOperations.ConnectionReference))
                        {
                            await WriteJsonAsync(context.Response, new { error = "A solution, supported component, ID, and explicit confirmation are required." }, HttpStatusCode.BadRequest);
                            continue;
                        }

                        operations.Delete(connection, request.SolutionUniqueName, request.ComponentType, request.Id, cancellationToken);
                        await output.WriteLineAsync($"Deleted component type {request.ComponentType}: {request.Id} from {environmentName}.");
                        await WriteJsonAsync(context.Response, new { success = true }, HttpStatusCode.OK);
                    }
                    else
                    {
                        await WriteJsonAsync(context.Response, new { error = "Not found." }, HttpStatusCode.NotFound);
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    break;
                }
                catch (JsonException exception)
                {
                    await WriteJsonAsync(context.Response, new { error = exception.Message }, HttpStatusCode.BadRequest);
                }
                catch (Exception exception) when (exception is not (HttpListenerException or IOException or ObjectDisposedException))
                {
                    await output.WriteLineAsync($"Solution Settings request failed: {exception.Message}");
                    await WriteJsonAsync(context.Response, new { error = exception.Message }, HttpStatusCode.InternalServerError);
                }
                catch (Exception exception) when (exception is HttpListenerException or IOException or ObjectDisposedException)
                {
                    await output.WriteLineAsync($"Solution Settings connection closed: {exception.Message}");
                }
                finally
                {
                    context.Response.Close();
                }
            }

            return 0;
        }

        private sealed record DeleteRequest(string? SolutionUniqueName, Guid Id, int ComponentType, bool Confirmed);

        private static Task WriteJsonAsync(HttpListenerResponse response, object value, HttpStatusCode status) =>
            WriteAsync(response, JsonSerializer.Serialize(value, JsonOptions), "application/json; charset=utf-8", status);

        private static async Task WriteAsync(HttpListenerResponse response, string content, string contentType, HttpStatusCode status)
        {
            response.StatusCode = (int)status;
            response.ContentType = contentType;
            response.Headers["Cache-Control"] = "no-store";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            var bytes = Encoding.UTF8.GetBytes(content);
            response.ContentLength64 = bytes.Length;
            await response.OutputStream.WriteAsync(bytes);
        }
    }
}
