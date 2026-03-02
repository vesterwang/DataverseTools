using DataverseTools.Core.Dataverse;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System.Reflection;

namespace DataverseTools.Tests;

public class DataverseFastSearchDisplayValueTests
{
    [Fact]
    public void ResolveDisplayValue_CombinesValueAndFormattedValue_ForOptionSet()
    {
        var entity = new Entity("audit");
        entity.Attributes["action"] = new OptionSetValue(64);
        entity.FormattedValues["action"] = "User Access via Web";

        var result = InvokeResolveDisplayValue(entity, "action", entity.Attributes["action"]);

        Assert.Equal("User Access via Web | 64", result);
    }

    [Fact]
    public void ResolveDisplayValue_CombinesValueAndFormattedValue_ForAliasedJoinAttribute()
    {
        var entity = new Entity("contact");
        entity.Attributes["a.statecode"] = new AliasedValue("account", "statecode", new OptionSetValue(0));
        entity.FormattedValues["a.statecode"] = "Active";

        var result = InvokeResolveDisplayValue(entity, "a.statecode", entity.Attributes["a.statecode"]);

        Assert.Equal("Active | 0", result);
    }

    [Fact]
    public void ResolveDisplayValue_CombinesIdAndName_ForLookup()
    {
        var entity = new Entity("contact");
        var lookupId = Guid.NewGuid();
        entity.Attributes["parentcustomerid"] = new EntityReference("account", lookupId);
        entity.FormattedValues["parentcustomerid"] = "Contoso Inc.";

        var result = InvokeResolveDisplayValue(entity, "parentcustomerid", entity.Attributes["parentcustomerid"]);

        Assert.Equal($"Contoso Inc. | {lookupId:D}", result);
    }

    [Fact]
    public void ResolveDisplayValue_FallsBackToRawFormatting_WhenNoFormattedValue()
    {
        var entity = new Entity("audit");
        entity.Attributes["action"] = new OptionSetValue(64);

        var result = InvokeResolveDisplayValue(entity, "action", entity.Attributes["action"]);

        Assert.Equal("64", result);
    }

    [Fact]
    public void ResolveDisplayValue_UsesFormattedValue_WhenBothAreIdentical()
    {
        var entity = new Entity("contact");
        entity.Attributes["status"] = "Active";
        entity.FormattedValues["status"] = "Active";

        var result = InvokeResolveDisplayValue(entity, "status", entity.Attributes["status"]);

        Assert.Equal("Active", result);
    }

    [Fact]
    public void ResolveDisplayValue_FallbackEntityReference_UsesDisplayNamePipeId_WhenNoFormattedValue()
    {
        var entity = new Entity("audit");
        var userId = Guid.NewGuid();
        entity.Attributes["userid"] = new EntityReference("systemuser", userId)
        {
            Name = "SYSTEM"
        };

        var result = InvokeResolveDisplayValue(entity, "userid", entity.Attributes["userid"]);

        Assert.Equal($"SYSTEM | {userId:D}", result);
    }

    [Fact]
    public void ResolveDisplayValue_NormalizesFormattedLookupText_WithGuid_WhenRawValueIsGuid()
    {
        var entity = new Entity("audit");
        var objectId = Guid.NewGuid();
        entity.Attributes["objectid"] = objectId;
        entity.FormattedValues["objectid"] = $"ApolloProdFirstParty ({objectId:D})";

        var result = InvokeResolveDisplayValue(entity, "objectid", entity.Attributes["objectid"]);

        Assert.Equal($"ApolloProdFirstParty | {objectId:D}", result);
    }

    [Fact]
    public void ResolveDisplayValue_NormalizesFormattedLookupText_WithGuid_WhenRawValueIsNotReference()
    {
        var entity = new Entity("audit");
        var userId = Guid.NewGuid();
        entity.Attributes["userid"] = "ignored";
        entity.FormattedValues["userid"] = $"SYSTEM ({userId:D})";

        var result = InvokeResolveDisplayValue(entity, "userid", entity.Attributes["userid"]);

        Assert.Equal($"SYSTEM | {userId:D}", result);
    }

    private static string InvokeResolveDisplayValue(Entity entity, string attributeKey, object? value)
    {
        var method = typeof(DataverseFastSearchOperations).GetMethod(
            "ResolveDisplayValue",
            System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);

        Assert.NotNull(method);
        return (string)method!.Invoke(null, [entity, attributeKey, value])!;
    }
}

