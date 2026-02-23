using DataverseTools.Core.Dataverse;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace DataverseTools.Core.Commands.Solution;

internal sealed class SolutionErDiagramHtmlWriter
{
  private const string TemplateResourceName = "DataverseTools.Core.Commands.Solution.Templates.ErDiagramTemplate.html";
  private static readonly Lazy<string> Template = new(LoadTemplate);

    public string Write(
        string outputPath,
        string solutionName,
        string environmentName,
    SolutionErDiagramModel model,
    bool showRelationshipLabels)
    {
        var serializerOptions = new JsonSerializerOptions
        {
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            WriteIndented = false
        };

        var payload = new
        {
            solution = solutionName,
            environment = environmentName,
          showRelationshipLabels,
            entities = model.Entities.Select(entity => new
            {
                id = entity.LogicalName,
                label = entity.DisplayName,
                logicalName = entity.LogicalName,
            schemaName = entity.SchemaName,
            fields = entity.Fields.Select(field => new
            {
              logicalName = field.LogicalName,
              displayName = field.DisplayName,
              typeName = NormalizeFieldTypeName(field.TypeName)
            })
            }),
            relationships = model.Relationships
            .Where(relationship => !string.Equals(relationship.FromEntity, relationship.ToEntity, StringComparison.OrdinalIgnoreCase))
            .GroupBy(relationship => BuildEntityPairKey(relationship.FromEntity, relationship.ToEntity), StringComparer.OrdinalIgnoreCase)
            .Select(group => group
              .OrderBy(relationship => GetRelationshipTypePriority(relationship.RelationshipType))
              .ThenBy(relationship => string.IsNullOrWhiteSpace(relationship.AttributeName) ? 1 : 0)
              .ThenBy(relationship => relationship.SchemaName, StringComparer.OrdinalIgnoreCase)
              .First())
            .Select(relationship => new
            {
                type = relationship.RelationshipType,
                from = relationship.FromEntity,
                to = relationship.ToEntity,
            fromCardinality = relationship.FromCardinality,
            toCardinality = relationship.ToCardinality,
                schemaName = relationship.SchemaName,
                attributeName = relationship.AttributeName
            })
        };

        var dataJson = JsonSerializer.Serialize(payload, serializerOptions);
        var html = Template.Value
            .Replace("{{SOLUTION_NAME}}", HtmlEncode(solutionName), StringComparison.Ordinal)
            .Replace("{{ENVIRONMENT_NAME}}", HtmlEncode(environmentName), StringComparison.Ordinal)
            .Replace("{{DATA_JSON}}", dataJson, StringComparison.Ordinal);

        var outputDirectory = Path.GetDirectoryName(outputPath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            outputDirectory = Directory.GetCurrentDirectory();
        }

        Directory.CreateDirectory(outputDirectory);
        File.WriteAllText(outputPath, html);
        return outputPath;
    }

      private static string LoadTemplate()
      {
        var assembly = Assembly.GetExecutingAssembly();
        using var stream = assembly.GetManifestResourceStream(TemplateResourceName);
        if (stream is null)
        {
          throw new InvalidOperationException($"Embedded HTML template '{TemplateResourceName}' was not found.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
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
}
