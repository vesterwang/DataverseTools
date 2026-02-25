using DataverseTools.Core.Dataverse;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Query;
using System.Reflection;

namespace DataverseTools.Tests;

public class DataverseFastSearchDisplayValueTests
{
    [Fact]
    public void ResolveDisplayValue_UsesFormattedValue_WhenPresent()
    {
        var entity = new Entity("audit");
        entity.Attributes["action"] = new OptionSetValue(64);
        entity.FormattedValues["action"] = "User Access via Web";

        var result = InvokeResolveDisplayValue(entity, "action", entity.Attributes["action"]);

        Assert.Equal("User Access via Web", result);
    }

    [Fact]
    public void ResolveDisplayValue_UsesFormattedValue_ForAliasedJoinAttribute()
    {
        var entity = new Entity("contact");
        entity.Attributes["a.statecode"] = new AliasedValue("account", "statecode", new OptionSetValue(0));
        entity.FormattedValues["a.statecode"] = "Active";

        var result = InvokeResolveDisplayValue(entity, "a.statecode", entity.Attributes["a.statecode"]);

        Assert.Equal("Active", result);
    }

    [Fact]
    public void ResolveDisplayValue_FallsBackToRawFormatting_WhenNoFormattedValue()
    {
        var entity = new Entity("audit");
        entity.Attributes["action"] = new OptionSetValue(64);

        var result = InvokeResolveDisplayValue(entity, "action", entity.Attributes["action"]);

        Assert.Equal("64", result);
    }

    private static string InvokeResolveDisplayValue(Entity entity, string attributeKey, object? value)
    {
        var method = typeof(DataverseFastSearchOperations).GetMethod(
            "ResolveDisplayValue",
            BindingFlags.Static | BindingFlags.NonPublic);

        Assert.NotNull(method);
        return (string)method!.Invoke(null, [entity, attributeKey, value])!;
    }
}
