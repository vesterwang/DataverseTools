using System.ServiceModel;
using System.Text;
using System.Text.Json;
using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Commands;
using DataverseTools.Core.Commands.Solution;
using DataverseTools.Core.Configuration;
using DataverseTools.Core.Dataverse;
using DataverseTools.Core.Runtime;
using DataverseTools.Tests.TestDoubles;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Tests;

public class SolutionCleanupTests
{
    [Fact]
    public async Task Command_WithoutParameters_OpensUiForActiveEnvironment()
    {
        var runner = new FakeUiRunner();
        var (runtime, _) = CreateRuntime(runner);
        Assert.Equal(0, await runtime.ExecuteAsync("Open-SolutionSettings", CancellationToken.None));
        Assert.Equal("dev", runner.Environment);
        Assert.Contains(new BuiltInModule().GetCommands(), command => command.Name == "Open-SolutionSettings");
    }

    [Theory]
    [InlineData("Open-SolutionSettings -UniqueName")]
    [InlineData("Open-SolutionSettings -UniqueName core")]
    public async Task Command_InvalidArguments_PrintsUsage(string input)
    {
        var runner = new FakeUiRunner();
        var (runtime, output) = CreateRuntime(runner);
        Assert.Equal(1, await runtime.ExecuteAsync(input, CancellationToken.None));
        Assert.Contains("Usage: Open-SolutionSettings", output.ToString());
        Assert.Null(runner.Environment);
    }

    [Fact]
    public async Task Command_Failure_ReturnsNonzeroAndReportsError()
    {
        var (runtime, output) = CreateRuntime(new FakeUiRunner { Fail = true });
        Assert.Equal(1, await runtime.ExecuteAsync("Open-SolutionSettings", CancellationToken.None));
        Assert.Contains("Command failed: UI could not start", output.ToString());
    }

    [Fact]
    public void DeploymentSettings_UsesSelectedSolutionMembership_BlankValuesAndFullConnectorIds()
    {
        var service = new FakeService { PageSize = 1, DependencyFailure = true };
        service.Solution["ismanaged"] = true;
        var variable = service.Add(380, "Endpoint", "contoso_endpoint");
        variable["defaultvalue"] = "source-default";
        var reference = service.Add(10000, "Reference", "contoso_reference", 10132);
        const string connectorId = "/providers/Microsoft.PowerApps/apis/shared_sql";
        reference["connectorid"] = connectorId;
        reference["connectionid"] = "source-connection";
        service.Add(380, "Other", "contoso_other", solutionId: Guid.NewGuid());
        service.Members.Add(service.Members[0]);
        var second = service.Add(380, "Second", "contoso_second");
        service.AddResource("broken.js", "")["content"] = "invalid-base64";

        using var settings = JsonDocument.Parse(new SolutionCleanupOperations()
            .GenerateDeploymentSettingsTemplate(service, "core", CancellationToken.None));

        var root = settings.RootElement;
        Assert.Equal(new[] { "EnvironmentVariables", "ConnectionReferences" }, root.EnumerateObject().Select(property => property.Name));
        var variables = root.GetProperty("EnvironmentVariables").EnumerateArray().ToArray();
        Assert.Equal(new[] { "contoso_endpoint", "contoso_second" }, variables.Select(item => item.GetProperty("SchemaName").GetString()));
        Assert.All(variables, item =>
        {
            Assert.Equal(2, item.EnumerateObject().Count());
            Assert.Equal("", item.GetProperty("Value").GetString());
        });
        var connection = Assert.Single(root.GetProperty("ConnectionReferences").EnumerateArray());
        Assert.Equal(3, connection.EnumerateObject().Count());
        Assert.Equal("contoso_reference", connection.GetProperty("LogicalName").GetString());
        Assert.Equal("", connection.GetProperty("ConnectionId").GetString());
        Assert.Equal(connectorId, connection.GetProperty("ConnectorId").GetString());
        Assert.DoesNotContain("source-default", root.GetRawText());
        Assert.DoesNotContain("source-connection", root.GetRawText());
        Assert.Empty(service.DependencyRequests);
        Assert.Empty(service.ResourcePages);
        Assert.Empty(service.Deleted);
    }

    [Fact]
    public void DeploymentSettings_EmptySolutionProducesEmptyArrays()
    {
        using var settings = JsonDocument.Parse(new SolutionCleanupOperations()
            .GenerateDeploymentSettingsTemplate(new FakeService(), "core", CancellationToken.None));
        Assert.Equal(0, settings.RootElement.GetProperty("EnvironmentVariables").GetArrayLength());
        Assert.Equal(0, settings.RootElement.GetProperty("ConnectionReferences").GetArrayLength());
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void DeploymentSettings_MissingSolutionNameIsRejected(string name)
    {
        Assert.Throws<ArgumentException>(() => new SolutionCleanupOperations()
            .GenerateDeploymentSettingsTemplate(new FakeService(), name, CancellationToken.None));
    }

    [Fact]
    public void DeploymentSettings_MissingSolutionOrRequiredMetadataFailsExplicitly()
    {
        var operations = new SolutionCleanupOperations();
        Assert.Contains("not found", Assert.Throws<InvalidOperationException>(() =>
            operations.GenerateDeploymentSettingsTemplate(new FakeService { SolutionExists = false }, "missing", CancellationToken.None)).Message);
        var service = new FakeService();
        var reference = service.Add(10000, "Reference", "contoso_reference");
        Assert.Contains("Connector ID", Assert.Throws<InvalidOperationException>(() =>
            operations.GenerateDeploymentSettingsTemplate(service, "core", CancellationToken.None)).Message);
        reference["connectionreferencelogicalname"] = "";
        Assert.Contains("Schema/logical name", Assert.Throws<InvalidOperationException>(() =>
            operations.GenerateDeploymentSettingsTemplate(service, "core", CancellationToken.None)).Message);
    }

    [Fact]
    public void DeploymentSettings_ServiceFailureIsNotAnEmptySuccess()
    {
        var service = new FakeService { QueryFailure = true };
        Assert.Throws<FaultException<OrganizationServiceFault>>(() => new SolutionCleanupOperations()
            .GenerateDeploymentSettingsTemplate(service, "core", CancellationToken.None));
    }

    [Fact]
    public void Review_ListsBothTypesAndGlobalDependencies_FlagsOnlySameTypeDuplicates()
    {
        var service = new FakeService();
        var first = service.Add(380, "Setting", "contoso_setting");
        var second = service.Add(380, " setting ", "contoso_setting2");
        var reference = service.Add(10000, "Setting", "contoso_ref", recordedType: 10132);
        first["type"] = new OptionSetValue(100000003);
        first.FormattedValues["type"] = "JSON";
        reference["connectorid"] = "/providers/Microsoft.PowerApps/apis/shared_keyvault";
        service.Add(380, "", "contoso_unnamed");
        service.Add(380, "", "contoso_unnamed2");
        var flowId = Guid.NewGuid();
        service.Records[flowId] = CloudFlow(flowId);
        service.Dependencies[first.Id] = [Dependency(flowId)];

        var report = new SolutionCleanupOperations().Review(service, "core", CancellationToken.None);

        Assert.Equal(5, report.Items.Count);
        Assert.Equal(2, report.Items.Count(item => item.IsDuplicate));
        Assert.True(report.Items.Single(item => item.Id == second.Id).CanDelete);
        var variable = report.Items.Single(item => item.Id == first.Id);
        Assert.False(variable.CanDelete);
        Assert.Equal(flowId, Assert.Single(variable.Dependencies!).ObjectId);
        Assert.Equal("Workflow / cloud flow", Assert.Single(variable.Dependencies!).ComponentTypeName);
        Assert.Equal("JSON", variable.TypeLabel);
        var connection = report.Items.Single(item => item.Id == reference.Id);
        Assert.False(connection.IsDuplicate);
        Assert.Equal("shared_keyvault", connection.TypeLabel);
        Assert.Equal(10132, service.DependencyRequests.Single(request => request.ObjectId == reference.Id).ComponentType);
    }

    [Fact]
    public void Review_ResolvesSharedFlowOnceAndKeepsEachDependencyStatus()
    {
        var service = new FakeService();
        var first = service.Add(380, "First", "first");
        var second = service.Add(10000, "Second", "second", 10132);
        var flowId = Guid.NewGuid();
        service.Records[flowId] = CloudFlow(flowId);
        service.Dependencies[first.Id] = [Dependency(flowId, 2)];
        service.Dependencies[second.Id] = [Dependency(flowId, 4)];

        var rows = new SolutionCleanupOperations().Review(service, "core", CancellationToken.None).Items;

        var dependencies = rows.SelectMany(item => item.Dependencies ?? []).ToArray();
        Assert.Equal(new[] { "Published", "Unpublished" }, dependencies.Select(dependency => dependency.DependencyType));
        Assert.All(dependencies, dependency =>
        {
            Assert.Equal("Send notification", dependency.Name);
            Assert.Equal("On", dependency.Status);
            Assert.Equal("workflow", dependency.RecordTable);
            Assert.True(dependency.IsCloudFlow);
        });
        Assert.Equal(("workflow", flowId), Assert.Single(service.RetrievedDetails));
    }

    [Fact]
    public void Review_InaccessibleObjectStillBlocksDeletionAndKeepsDependencyStatus()
    {
        var service = new FakeService();
        var item = service.Add(380, "Setting", "setting");
        var workflowId = Guid.NewGuid();
        service.Dependencies[item.Id] = [Dependency(workflowId)];

        var reviewed = Assert.Single(new SolutionCleanupOperations().Review(service, "core", CancellationToken.None).Items);

        var dependency = Assert.Single(reviewed.Dependencies ?? []);
        Assert.Equal(workflowId, dependency.ObjectId);
        Assert.Equal("Published", dependency.DependencyType);
        Assert.Null(dependency.RecordTable);
        Assert.Contains("record unavailable", dependency.DetailsError);
        Assert.False(reviewed.CanDelete);
    }

    [Fact]
    public void Review_PagesMembershipAndDeduplicatesRepeatedComponents()
    {
        var service = new FakeService { PageSize = 1 };
        var first = service.Add(380, "First", "first");
        service.Add(10000, "Second", "second");
        service.Members.Add(service.Members[0]);
        var report = new SolutionCleanupOperations().Review(service, "core", CancellationToken.None);
        Assert.Equal(2, report.Items.Count);
        Assert.Single(report.Items, item => item.Id == first.Id);
        Assert.Equal(new[] { 1, 2, 1 }, service.RequestedPages);
    }

    [Fact]
    public void Review_ReturnsAll332ConnectionReferencesWithRecordedCodesAcrossPages()
    {
        var service = new FakeService { PageSize = 100 };
        var ids = Enumerable.Range(1, 332)
            .Select(index => service.Add(10000, $"Reference {index}", $"reference{index}", 10132).Id)
            .ToHashSet();
        service.Add(10000, "Other solution", "other", 10067, solutionId: Guid.NewGuid());

        var items = new SolutionCleanupOperations().Review(service, "core", CancellationToken.None).Items;

        Assert.Equal(332, items.Count);
        Assert.True(ids.SetEquals(items.Select(item => item.Id)));
        Assert.All(items, item => Assert.Equal(10000, item.ComponentType));
        Assert.All(service.DependencyRequests, request => Assert.Equal(10132, request.ComponentType));
        Assert.Equal(new[] { 1, 1, 2, 3, 4 }, service.RequestedPages);
    }

    [Fact]
    public void ReviewAndDelete_AmbiguousConnectionReferenceCode_FailsClosed()
    {
        var service = new FakeService();
        var reference = service.Add(10000, "Reference", "reference", 10132);
        service.Members.Add(new Entity("solutioncomponent", Guid.NewGuid())
        {
            ["objectid"] = reference.Id,
            ["solutionid"] = new EntityReference("solution", service.Solution.Id),
            ["componenttype"] = new OptionSetValue(10067)
        });
        var operations = new SolutionCleanupOperations();

        var item = Assert.Single(operations.Review(service, "core", CancellationToken.None).Items);
        Assert.Contains("unambiguous", item.DependencyError);
        Assert.False(item.CanDelete);
        Assert.Throws<InvalidOperationException>(() => operations.Delete(service, "core", 10000, item.Id, CancellationToken.None));
        Assert.Empty(service.DependencyRequests);
        Assert.Empty(service.Deleted);
    }

    [Fact]
    public void Review_DependencyFailure_IsExplicitAndCannotDelete()
    {
        var service = new FakeService { DependencyFailure = true };
        service.Add(380, "Setting", "setting");
        var item = Assert.Single(new SolutionCleanupOperations().Review(service, "core", CancellationToken.None).Items);
        Assert.Null(item.Dependencies);
        Assert.Contains("dependency denied", item.DependencyError);
        Assert.False(item.CanDelete);
    }

    [Fact]
    public void Review_ScansPublishedAndDraftJavaScriptInSolutionAndDeduplicatesMatches()
    {
        var service = new FakeService { PageSize = 1 };
        var used = service.Add(380, "Used", "contoso_endpoint");
        var unused = service.Add(380, "Unused", "contoso_key");
        service.AddResource("a.js", "const value = 'CONTOSO_ENDPOINT';", $"const id = '{used.Id:D}';");
        service.AddResource("b.js", "const value = 'contoso_endpoint_backup';", "const key = 'contoso_endpoint';");
        service.AddResource("c.js", "const value = 'contoso_key_backup';");
        service.AddResource("other.js", "'contoso_key'", solutionId: Guid.NewGuid());
        service.AddResource("markup.html", "'contoso_key'", resourceType: 1);

        var report = new SolutionCleanupOperations().Review(service, "core", CancellationToken.None);

        var matched = report.Items.Single(item => item.Id == used.Id);
        Assert.Equal(new[] { "a.js", "b.js" }, matched.JavaScriptReferences?.Select(reference => reference.Name));
        Assert.False(matched.CanDelete);
        var unmatched = report.Items.Single(item => item.Id == unused.Id);
        Assert.Empty(unmatched.JavaScriptReferences ?? throw new InvalidOperationException("Scan was not returned."));
        Assert.True(unmatched.CanDelete);
        Assert.Equal(new[] { (false, 1), (false, 2), (false, 3), (true, 1), (true, 2), (true, 3) }, service.ResourcePages);
    }

    [Fact]
    public void Delete_RechecksJavaScriptAndBlocksNewLiteralReference()
    {
        var service = new FakeService();
        var variable = service.Add(380, "Endpoint", "contoso_endpoint");
        var operations = new SolutionCleanupOperations();
        Assert.True(Assert.Single(operations.Review(service, "core", CancellationToken.None).Items).CanDelete);
        service.AddResource("new.js", "const name = 'other';", $"const id = '{{{variable.Id:D}}}';");

        Assert.Contains("JavaScript web resources", Assert.Throws<InvalidOperationException>(() =>
            operations.Delete(service, "core", 380, variable.Id, CancellationToken.None)).Message);
        Assert.Empty(service.Deleted);
    }

    [Fact]
    public void JavaScriptScan_InvalidResourceContentBlocksDeletion()
    {
        var service = new FakeService();
        var variable = service.Add(380, "Endpoint", "contoso_endpoint");
        service.AddResource("broken.js", "")["content"] = "not valid base64";
        var operations = new SolutionCleanupOperations();

        var item = Assert.Single(operations.Review(service, "core", CancellationToken.None).Items);
        Assert.Contains("broken.js", item.JavaScriptScanError);
        Assert.Null(item.JavaScriptReferences);
        Assert.False(item.CanDelete);
        Assert.Throws<InvalidDataException>(() => operations.Delete(service, "core", 380, variable.Id, CancellationToken.None));
        Assert.Empty(service.Deleted);
    }

    [Fact]
    public void Review_MissingSolution_FailsExplicitly()
    {
        var service = new FakeService { SolutionExists = false };
        Assert.Contains("not found", Assert.Throws<InvalidOperationException>(() =>
            new SolutionCleanupOperations().Review(service, "missing", CancellationToken.None)).Message);
    }

    [Theory]
    [InlineData(380, "environmentvariabledefinition", 380)]
    [InlineData(10000, "connectionreference", 10132)]
    public void Delete_ZeroDependencies_DeletesCorrectTable(int type, string table, int recordedType)
    {
        var service = new FakeService();
        var item = service.Add(type, "Unused", "unused", recordedType);
        new SolutionCleanupOperations().Delete(service, "core", type, item.Id, CancellationToken.None);
        Assert.Equal((table, item.Id), Assert.Single(service.Deleted));
        var request = Assert.Single(service.DependencyRequests);
        Assert.Equal(item.Id, request.ObjectId);
        Assert.Equal(recordedType, request.ComponentType);
    }

    [Fact]
    public void Delete_RechecksDependenciesAfterReview_AndRefusesNewDependency()
    {
        var service = new FakeService();
        var item = service.Add(10000, "Reference", "reference", 10132);
        var operations = new SolutionCleanupOperations();
        Assert.True(Assert.Single(operations.Review(service, "core", CancellationToken.None).Items).CanDelete);
        service.Dependencies[item.Id] = [Dependency(Guid.NewGuid())];
        Assert.Contains("has dependencies", Assert.Throws<InvalidOperationException>(() =>
            operations.Delete(service, "core", 10000, item.Id, CancellationToken.None)).Message);
        Assert.Empty(service.Deleted);
        Assert.All(service.DependencyRequests, request => Assert.Equal(10132, request.ComponentType));
        Assert.Empty(service.RetrievedDetails);
    }

    [Theory]
    [InlineData("managed-component")]
    [InlineData("managed-solution")]
    [InlineData("not-in-solution")]
    [InlineData("unknown-managed-status")]
    [InlineData("dependency-error")]
    [InlineData("delete-error")]
    public void Delete_UnsafeOrFailedOperation_NeverReportsSuccess(string scenario)
    {
        var service = new FakeService();
        var item = service.Add(380, "Setting", "setting");
        switch (scenario)
        {
            case "managed-component": item["ismanaged"] = true; break;
            case "managed-solution": service.Solution["ismanaged"] = true; break;
            case "not-in-solution": service.Members.Clear(); break;
            case "unknown-managed-status": item.Attributes.Remove("ismanaged"); break;
            case "dependency-error": service.DependencyFailure = true; break;
            case "delete-error": service.DeleteFailure = true; break;
        }

        Assert.ThrowsAny<Exception>(() => new SolutionCleanupOperations().Delete(service, "core", 380, item.Id, CancellationToken.None));
        Assert.Empty(service.Deleted);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(381)]
    public void Delete_RejectsUnsupportedTypes(int type)
    {
        var service = new FakeService();
        Assert.Throws<ArgumentException>(() =>
            new SolutionCleanupOperations().Delete(service, "core", type, Guid.NewGuid(), CancellationToken.None));
        Assert.Empty(service.Deleted);
    }

    private static Entity CloudFlow(Guid id) => new("workflow", id)
    {
        ["name"] = "Send notification",
        ["category"] = new OptionSetValue(5),
        ["statecode"] = new OptionSetValue(1)
    };

    private static Entity Dependency(Guid id, int status = 2) => new("dependency")
    {
        ["dependentcomponentobjectid"] = id,
        ["dependentcomponenttype"] = new OptionSetValue(29),
        ["dependencytype"] = new OptionSetValue(status)
    };

    private static (CommandRuntime Runtime, StringWriter Output) CreateRuntime(FakeUiRunner runner)
    {
        var configuration = new ToolsConfiguration
        {
            Environments = [new EnvironmentDefinition
            {
                Name = "dev",
                ConnectionString = "AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=app;RedirectUri=http://localhost;"
            }]
        };
        var session = new EnvironmentSession();
        session.UseEnvironment("dev");
        var output = new StringWriter();
        var runtime = new CommandRuntime(session, configuration, new InMemoryConfigurationStore(configuration),
            new FakeConnectionFactory(), new EarlyBoundInspector(), output);
        runtime.RegisterModule(new SingleCommandModule(new OpenSolutionSettingsCommand(runner)));
        return (runtime, output);
    }

    private sealed class FakeUiRunner : OpenSolutionSettingsCommand.ISolutionCleanupUiRunner
    {
        public string? Environment { get; private set; }
        public bool Fail { get; init; }

        public Task<int> RunAsync(TextWriter output, ServiceClient connection, string environmentName,
            string? environmentUrl, CancellationToken cancellationToken)
        {
            if (Fail) throw new InvalidOperationException("UI could not start");
            Environment = environmentName;
            return Task.FromResult(0);
        }
    }

    private sealed class FakeConnectionFactory : IConnectionFactory
    {
        public Task<ServiceClient> ConnectAsync(EnvironmentDefinition environment, CancellationToken cancellationToken) =>
            Task.FromResult<ServiceClient>(null!);
    }

    private sealed class SingleCommandModule(IToolCommand command) : IToolModule
    {
        public IEnumerable<IToolCommand> GetCommands() => [command];
    }

    private sealed class FakeService : IOrganizationService
    {
        public Entity Solution { get; } = new("solution", Guid.NewGuid()) { ["ismanaged"] = false };
        public bool SolutionExists { get; init; } = true;
        public int PageSize { get; init; } = 5000;
        public bool DependencyFailure { get; set; }
        public bool DeleteFailure { get; set; }
        public bool QueryFailure { get; init; }
        public List<Entity> Members { get; } = [];
        public Dictionary<Guid, Entity> Records { get; } = [];
        public Dictionary<Guid, Entity[]> Dependencies { get; } = [];
        public List<RetrieveDependenciesForDeleteRequest> DependencyRequests { get; } = [];
        public List<int> RequestedPages { get; } = [];
        public List<(bool Draft, int Page)> ResourcePages { get; } = [];
        public List<(string, Guid)> RetrievedDetails { get; } = [];
        public List<(string, Guid)> Deleted { get; } = [];
        private readonly List<(Guid SolutionId, Entity Published, Entity Draft)> resources = [];

        public Entity AddResource(string name, string content, string? draft = null, Guid? solutionId = null, int resourceType = 3)
        {
            var id = Guid.NewGuid();
            Entity Create(string source) => new("webresource", id)
            {
                ["name"] = name,
                ["webresourcetype"] = new OptionSetValue(resourceType),
                ["content"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(source))
            };
            var published = Create(content);
            resources.Add((solutionId ?? Solution.Id, published, draft is null ? published : Create(draft)));
            return published;
        }

        public Entity Add(int type, string name, string schema, int? recordedType = null, Guid? solutionId = null)
        {
            var table = type == 380 ? "environmentvariabledefinition" : "connectionreference";
            var entity = new Entity(table, Guid.NewGuid()) { ["ismanaged"] = false };
            entity[type == 380 ? "displayname" : "connectionreferencedisplayname"] = name;
            entity[type == 380 ? "schemaname" : "connectionreferencelogicalname"] = schema;
            Records[entity.Id] = entity;
            Members.Add(new Entity("solutioncomponent", Guid.NewGuid())
            {
                ["objectid"] = entity.Id,
                ["solutionid"] = new EntityReference("solution", solutionId ?? Solution.Id),
                ["componenttype"] = new OptionSetValue(recordedType ?? type)
            });
            return entity;
        }

        public EntityCollection RetrieveMultiple(QueryBase query)
        {
            if (QueryFailure)
            {
                throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault(), new FaultReason("query denied"));
            }

            var expression = Assert.IsType<QueryExpression>(query);
            if (expression.EntityName == "solution")
            {
                Assert.Contains(expression.Criteria.Conditions, condition => condition.AttributeName == "uniquename");
                return new EntityCollection(SolutionExists ? [Solution] : []);
            }

            if (expression.EntityName == "webresource") return GetResourcePage(expression, false);

            Assert.Equal("solutioncomponent", expression.EntityName);
            Assert.Contains(expression.Criteria.Conditions, condition =>
                condition.AttributeName == "solutionid" && Equals(condition.Values.Single(), Solution.Id));
            var link = Assert.Single(expression.LinkEntities);
            Assert.Equal(JoinOperator.Inner, link.JoinOperator);
            Assert.Equal("objectid", link.LinkFromAttributeName);
            Assert.Equal(link.LinkToEntityName + "id", link.LinkToAttributeName);
            var rows = Members.Where(member => expression.Criteria.Conditions.All(condition =>
                    condition.Operator == ConditionOperator.Equal && Equals(member[condition.AttributeName] switch
                    {
                        EntityReference reference => reference.Id,
                        OptionSetValue option => option.Value,
                        var value => value
                    }, condition.Values.Single())))
                .Where(member => Records.TryGetValue((Guid)member["objectid"], out var record) && record.LogicalName == link.LinkToEntityName)
                .ToArray();
            var page = expression.PageInfo.PageNumber;
            RequestedPages.Add(page);
            if (page > 1) Assert.Equal("cookie", expression.PageInfo.PagingCookie);
            var result = rows.Skip((page - 1) * PageSize).Take(PageSize).Select(member =>
            {
                var row = new Entity("solutioncomponent", member.Id);
                foreach (var column in expression.ColumnSet.Columns)
                {
                    if (member.Attributes.TryGetValue(column, out var value)) row[column] = value;
                }
                var record = Records[(Guid)member["objectid"]];
                foreach (var column in link.Columns.Columns)
                {
                    var alias = $"{link.EntityAlias}.{column}";
                    if (record.Attributes.TryGetValue(column, out var value)) row[alias] = new AliasedValue(record.LogicalName, column, value);
                    if (record.FormattedValues.TryGetValue(column, out var label)) row.FormattedValues[alias] = label;
                }
                return row;
            }).ToList();
            return new EntityCollection(result)
            {
                MoreRecords = page * PageSize < rows.Length,
                PagingCookie = "cookie"
            };
        }

        public Entity Retrieve(string entityName, Guid id, ColumnSet columnSet)
        {
            RetrievedDetails.Add((entityName, id));
            Assert.False(columnSet.AllColumns);
            if (Records.TryGetValue(id, out var record) && record.LogicalName == entityName)
            {
                return record;
            }

            throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault(), new FaultReason("record unavailable"));
        }

        public OrganizationResponse Execute(OrganizationRequest request)
        {
            if (request is RetrieveUnpublishedMultipleRequest unpublished)
            {
                var result = new RetrieveUnpublishedMultipleResponse();
                result.Results["EntityCollection"] = GetResourcePage(Assert.IsType<QueryExpression>(unpublished.Query), true);
                return result;
            }

            var dependencyRequest = Assert.IsType<RetrieveDependenciesForDeleteRequest>(request);
            DependencyRequests.Add(dependencyRequest);
            if (DependencyFailure) throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault(), new FaultReason("dependency denied"));
            var response = new RetrieveDependenciesForDeleteResponse();
            response.Results["EntityCollection"] = new EntityCollection(
                Dependencies.TryGetValue(dependencyRequest.ObjectId, out var dependencies) ? dependencies : []);
            return response;
        }

        private EntityCollection GetResourcePage(QueryExpression query, bool unpublished)
        {
            Assert.Equal("webresource", query.EntityName);
            Assert.Contains(query.Criteria.Conditions, condition => condition.AttributeName == "webresourcetype"
                && condition.Operator == ConditionOperator.Equal && Equals(condition.Values.Single(), 3));
            var link = Assert.Single(query.LinkEntities);
            Assert.Equal(("solutioncomponent", "webresourceid", "objectid", JoinOperator.Exists),
                (link.LinkToEntityName, link.LinkFromAttributeName, link.LinkToAttributeName, link.JoinOperator));
            Assert.Contains(link.LinkCriteria.Conditions, condition => condition.AttributeName == "solutionid"
                && condition.Operator == ConditionOperator.Equal && Equals(condition.Values.Single(), Solution.Id));
            Assert.Contains(link.LinkCriteria.Conditions, condition => condition.AttributeName == "componenttype"
                && condition.Operator == ConditionOperator.Equal && Equals(condition.Values.Single(), 61));
            var rows = resources.Where(resource => resource.SolutionId == Solution.Id
                    && resource.Published.GetAttributeValue<OptionSetValue>("webresourcetype").Value == 3)
                .Select(resource => unpublished ? resource.Draft : resource.Published).ToArray();
            var page = query.PageInfo.PageNumber;
            ResourcePages.Add((unpublished, page));
            if (page > 1) Assert.Equal("resource-cookie", query.PageInfo.PagingCookie);
            return new EntityCollection(rows.Skip((page - 1) * PageSize).Take(PageSize).ToArray())
            {
                MoreRecords = page * PageSize < rows.Length,
                PagingCookie = "resource-cookie"
            };
        }

        public void Delete(string entityName, Guid id)
        {
            if (DeleteFailure) throw new FaultException<OrganizationServiceFault>(new OrganizationServiceFault(), new FaultReason("delete denied"));
            Deleted.Add((entityName, id));
        }

        public Guid Create(Entity entity) => throw new NotSupportedException();
        public void Update(Entity entity) => throw new NotSupportedException();
        public void Associate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();
        public void Disassociate(string entityName, Guid entityId, Relationship relationship, EntityReferenceCollection relatedEntities) => throw new NotSupportedException();
    }
}
