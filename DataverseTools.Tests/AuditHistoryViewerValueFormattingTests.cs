using System.Reflection;
using DataverseTools.Core.Commands.Core;
using Microsoft.Xrm.Sdk;

namespace DataverseTools.Tests;

public class AuditHistoryViewerValueFormattingTests
{
    [Fact]
    public void FormatAuditValue_UsesDisplayNamePipeValue_ForOptionSetFormattedValue()
    {
        var entity = new Entity("audit");
        entity.Attributes["action"] = new OptionSetValue(64);
        entity.FormattedValues["action"] = "Audit Change at Entity Level";

        var result = InvokeFormatAuditValue(entity, "action", entity.Attributes["action"]);

        Assert.Equal("Audit Change at Entity Level | 64", result);
    }

    [Fact]
    public void FormatAuditValue_UsesDisplayNamePipeId_ForEntityReferenceFormattedValue()
    {
        var entity = new Entity("audit");
        var userId = Guid.NewGuid();
        entity.Attributes["userid"] = new EntityReference("systemuser", userId);
        entity.FormattedValues["userid"] = "Samantha Jenkins";

        var result = InvokeFormatAuditValue(entity, "userid", entity.Attributes["userid"]);

        Assert.Equal($"Samantha Jenkins | {userId:D}", result);
    }

    [Fact]
    public void FormatAuditValue_FallbackEntityReference_UsesDisplayNamePipeId()
    {
        var entityReferenceId = Guid.NewGuid();
        var value = new EntityReference("account", entityReferenceId)
        {
            Name = "Contoso"
        };

        var result = InvokeFormatAuditValue(null, "objectid", value);

        Assert.Equal($"Contoso | {entityReferenceId:D}", result);
    }

    [Fact]
    public void MapAuditRow_IncludesAllAttributesInValues()
    {
        var auditId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        var entity = new Entity("audit") { Id = auditId };
        entity.Attributes["auditid"] = auditId;
        entity.Attributes["userid"] = new EntityReference("systemuser", userId) { Name = "SYSTEM" };
        entity.Attributes["customfield"] = "custom-value";
        entity.FormattedValues["userid"] = "SYSTEM";

        var row = InvokeMapAuditRow(entity);

        Assert.Equal(auditId, row.AuditId);
        Assert.Equal("SYSTEM | " + userId.ToString("D"), row.Values["userid"]);
        Assert.Equal("custom-value", row.Values["customfield"]);
    }

    private static string InvokeFormatAuditValue(Entity? source, string attributeName, object? value)
    {
        var providerType = typeof(OpenAuditHistoryViewerCommand).GetNestedType("DefaultAuditHistoryProvider", BindingFlags.NonPublic);
        Assert.NotNull(providerType);

        var method = providerType!.GetMethod("FormatAuditValue", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        return (string)method!.Invoke(null, [source, attributeName, value])!;
    }

    private static OpenAuditHistoryViewerCommand.AuditRowData InvokeMapAuditRow(Entity entity)
    {
        var providerType = typeof(OpenAuditHistoryViewerCommand).GetNestedType("DefaultAuditHistoryProvider", BindingFlags.NonPublic);
        Assert.NotNull(providerType);

        var method = providerType!.GetMethod("MapAuditRow", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        return (OpenAuditHistoryViewerCommand.AuditRowData)method!.Invoke(null, [entity])!;
    }
}
