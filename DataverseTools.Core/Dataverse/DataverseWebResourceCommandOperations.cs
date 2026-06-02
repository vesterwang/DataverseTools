using Microsoft.Crm.Sdk.Messages;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed class DataverseWebResourceCommandOperations : IWebResourceCommandOperations
{
    private const int WebResourceComponentType = 61;

    public Task<IReadOnlyDictionary<string, WebResourceSummary>> GetWebResourcesByNameAsync(
        ServiceClient connection,
        IReadOnlyCollection<string> names,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<string, WebResourceSummary>(StringComparer.OrdinalIgnoreCase);
        var distinctNames = names
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (distinctNames.Length == 0)
        {
            return Task.FromResult<IReadOnlyDictionary<string, WebResourceSummary>>(result);
        }

        foreach (var batch in distinctNames.Chunk(500))
        {
            var query = new QueryExpression("webresource")
            {
                ColumnSet = new ColumnSet("webresourceid", "name", "displayname", "webresourcetype", "content")
            };
            query.Criteria.AddCondition("name", ConditionOperator.In, batch.Cast<object>().ToArray());

            foreach (var entity in connection.RetrieveMultiple(query).Entities)
            {
                var name = entity.GetAttributeValue<string>("name") ?? string.Empty;
                if (string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                result[name] = new WebResourceSummary(
                    entity.GetAttributeValue<Guid>("webresourceid"),
                    name,
                    entity.GetAttributeValue<string>("displayname") ?? string.Empty,
                    entity.GetAttributeValue<OptionSetValue>("webresourcetype")?.Value ?? 0,
                    entity.GetAttributeValue<string>("content") ?? string.Empty);
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, WebResourceSummary>>(result);
    }

    public Task<Guid> CreateWebResourceAsync(
        ServiceClient connection,
        WebResourceUpsert webResource,
        string? solutionUniqueName,
        CancellationToken cancellationToken)
    {
        var entity = ToEntity(webResource);
        var id = connection.Create(entity);

        if (!string.IsNullOrWhiteSpace(solutionUniqueName))
        {
            connection.Execute(new AddSolutionComponentRequest
            {
                ComponentId = id,
                ComponentType = WebResourceComponentType,
                SolutionUniqueName = solutionUniqueName,
                AddRequiredComponents = false
            });
        }

        return Task.FromResult(id);
    }

    public Task UpdateWebResourceAsync(
        ServiceClient connection,
        Guid webResourceId,
        WebResourceUpsert webResource,
        CancellationToken cancellationToken)
    {
        var entity = ToEntity(webResource);
        entity.Id = webResourceId;
        connection.Update(entity);
        return Task.CompletedTask;
    }

    public Task DeleteWebResourceAsync(ServiceClient connection, Guid webResourceId, CancellationToken cancellationToken)
    {
        connection.Delete("webresource", webResourceId);
        return Task.CompletedTask;
    }

    public Task PublishWebResourcesAsync(ServiceClient connection, IReadOnlyCollection<Guid> webResourceIds, CancellationToken cancellationToken)
    {
        var ids = webResourceIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return Task.CompletedTask;
        }

        var webResourcesXml = string.Concat(ids.Select(id => $"<webresource>{id:D}</webresource>"));
        connection.Execute(new PublishXmlRequest
        {
            ParameterXml = $"<importexportxml><webresources>{webResourcesXml}</webresources></importexportxml>"
        });
        return Task.CompletedTask;
    }

    private static Entity ToEntity(WebResourceUpsert webResource)
    {
        var entity = new Entity("webresource")
        {
            ["name"] = webResource.Name,
            ["displayname"] = webResource.DisplayName,
            ["webresourcetype"] = new OptionSetValue(webResource.TypeCode),
            ["content"] = webResource.Content
        };
        return entity;
    }
}
