using DataverseTools.Core.Runtime;

namespace DataverseTools.Tests;

public class CommandArgumentExtensionsTests
{
    [Fact]
    public void TryGetValue_GenericInt_Succeeds()
    {
        IReadOnlyDictionary<string, string> arguments = new Dictionary<string, string>
        {
            ["StartRowNumber"] = "42"
        };

        var result = arguments.TryGetValue<int>("StartRowNumber", out var value);

        Assert.True(result);
        Assert.Equal(42, value);
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("1", true)]
    [InlineData("yes", true)]
    [InlineData("on", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("no", false)]
    [InlineData("off", false)]
    public void TryGetValue_GenericBool_SupportsCommonFormats(string raw, bool expected)
    {
        IReadOnlyDictionary<string, string> arguments = new Dictionary<string, string>
        {
            ["Flag"] = raw
        };

        var result = arguments.TryGetValue<bool>("Flag", out var value);

        Assert.True(result);
        Assert.Equal(expected, value);
    }

    [Fact]
    public void TryGetValue_WithAliases_ReturnsFirstMatch()
    {
        IReadOnlyDictionary<string, string> arguments = new Dictionary<string, string>
        {
            ["ObjectType"] = "entity"
        };

        var result = arguments.TryGetValue<string>(out var value, "Object", "ObjectType");

        Assert.True(result);
        Assert.Equal("entity", value);
    }

    [Fact]
    public void TryGetValue_InvalidType_ReturnsFalse()
    {
        IReadOnlyDictionary<string, string> arguments = new Dictionary<string, string>
        {
            ["BatchSize"] = "invalid"
        };

        var result = arguments.TryGetValue<int>("BatchSize", out _);

        Assert.False(result);
    }
}
