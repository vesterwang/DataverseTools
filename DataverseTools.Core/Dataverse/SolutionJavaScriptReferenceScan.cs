using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;

namespace DataverseTools.Core.Dataverse;

public sealed record SolutionJavaScriptReference(Guid Id, string Name);

internal static class SolutionJavaScriptReferenceScan
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private static readonly Regex Identifiers = new(
        @"(?<![\w$])[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}(?![\w$])|[\w$]+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    internal static IReadOnlyDictionary<Guid, IReadOnlyList<SolutionJavaScriptReference>> Scan(
        IOrganizationService service, Guid solutionId, IReadOnlyCollection<(Guid Id, string SchemaName)> variables,
        CancellationToken cancellationToken)
    {
        var lookup = variables.SelectMany(variable => new[]
            {
                (Token: variable.SchemaName, variable.Id),
                (Token: variable.Id.ToString("D"), variable.Id)
            })
            .Where(item => !string.IsNullOrWhiteSpace(item.Token))
            .ToLookup(item => item.Token, item => item.Id, StringComparer.OrdinalIgnoreCase);
        var results = variables.ToDictionary(variable => variable.Id, _ => new Dictionary<Guid, SolutionJavaScriptReference>());
        if (results.Count == 0) return new Dictionary<Guid, IReadOnlyList<SolutionJavaScriptReference>>();

        foreach (var unpublished in new[] { false, true })
        {
            var query = new QueryExpression("webresource")
            {
                ColumnSet = new ColumnSet("name", "content"),
                PageInfo = new PagingInfo { Count = 100, PageNumber = 1 }
            };
            query.Criteria.AddCondition("webresourcetype", ConditionOperator.Equal, 3);
            query.AddOrder("webresourceid", OrderType.Ascending);
            var membership = query.AddLink("solutioncomponent", "webresourceid", "objectid", JoinOperator.Exists);
            membership.LinkCriteria.AddCondition("solutionid", ConditionOperator.Equal, solutionId);
            membership.LinkCriteria.AddCondition("componenttype", ConditionOperator.Equal, 61);

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = unpublished
                    ? ((RetrieveUnpublishedMultipleResponse)service.Execute(new RetrieveUnpublishedMultipleRequest { Query = query })).EntityCollection
                    : service.RetrieveMultiple(query);
                if (page is null)
                {
                    throw new InvalidDataException("Dataverse did not return JavaScript scan results.");
                }

                foreach (var resource in page.Entities)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var name = resource.GetAttributeValue<string>("name") ?? resource.Id.ToString("D");
                    var encoded = resource.GetAttributeValue<string>("content");
                    if (encoded is null)
                    {
                        throw new InvalidDataException($"JavaScript content was not returned for '{name}'.");
                    }

                    string source;
                    try
                    {
                        source = Utf8.GetString(Convert.FromBase64String(encoded));
                    }
                    catch (Exception exception) when (exception is FormatException or DecoderFallbackException)
                    {
                        throw new InvalidDataException($"Unable to decode JavaScript content for '{name}'.", exception);
                    }

                    var reference = new SolutionJavaScriptReference(resource.Id, name);
                    foreach (Match match in Identifiers.Matches(source))
                    {
                        foreach (var id in lookup[match.Value])
                        {
                            results[id].TryAdd(resource.Id, reference);
                        }
                    }
                }

                if (!page.MoreRecords) break;
                query.PageInfo.PageNumber++;
                query.PageInfo.PagingCookie = page.PagingCookie;
            }
        }

        return results.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<SolutionJavaScriptReference>)pair.Value.Values
            .OrderBy(reference => reference.Name, StringComparer.OrdinalIgnoreCase).ToArray());
    }
}
