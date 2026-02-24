using DataverseTools.Core.Runtime;
using DataverseTools.Core.Commands.EarlyBound;
using DataverseTools.Tests.TestDoubles;

namespace DataverseTools.Tests;

public class CommandCompletionTests
{
    [Fact]
    public void GetCommandMatches_FiltersAndSorts()
    {
        var commands = new IToolCommand[]
        {
            new TestCommand("List-Command"),
            new TestCommand("Get-Command"),
            new TestCommand("Get-Help")
        };

        var matches = CommandCompletion.GetCommandMatches(commands, "Get-");

        Assert.Equal(new[] { "Get-Command", "Get-Help" }, matches);
    }

    [Fact]
    public void GetCommandMatches_UsesFullTextSearch()
    {
        var commands = new IToolCommand[]
        {
            new TestCommand("List-Command"),
            new TestCommand("Get-Command"),
            new TestCommand("Get-Help")
        };

        var matches = CommandCompletion.GetCommandMatches(commands, "Help");

        Assert.Equal(new[] { "Get-Help" }, matches);
    }

    [Fact]
    public void GetCommandMatches_PrefersPrefixMatchesOverFullTextMatches()
    {
        var commands = new IToolCommand[]
        {
            new TestCommand("Get-Help"),
            new TestCommand("Forget-Command")
        };

        var matches = CommandCompletion.GetCommandMatches(commands, "Get");

        Assert.Equal(new[] { "Get-Help" }, matches);
    }

    [Fact]
    public void GetCommandMatches_EmptyPrefix_ReturnsAllSorted()
    {
        var commands = new IToolCommand[]
        {
            new TestCommand("List-Command"),
            new TestCommand("Get-Command"),
            new TestCommand("Get-Help")
        };

        var matches = CommandCompletion.GetCommandMatches(commands, string.Empty);

        Assert.Equal(new[] { "Get-Command", "Get-Help", "List-Command" }, matches);
    }

    [Fact]
    public void GetArgumentMatches_ReturnsNamesAndAliases()
    {
        var command = new CommandWithArguments();

        var matches = CommandCompletion.GetArgumentMatches(command, "N");

        Assert.Equal(new[] { "Name", "Nickname" }, matches);
    }

    [Fact]
    public void GetArgumentMatches_UsesFullTextSearch()
    {
        var command = new CommandWithArguments();

        var matches = CommandCompletion.GetArgumentMatches(command, "ick");

        Assert.Equal(new[] { "Nickname" }, matches);
    }

    [Fact]
    public void GetArgumentMatches_PrefersPrefixMatchesOverFullTextMatches()
    {
        var command = new CommandWithPrefixAndContainsArgumentNames();

        var matches = CommandCompletion.GetArgumentMatches(command, "Name");

        Assert.Equal(new[] { "Name" }, matches);
    }

    [Fact]
    public void GetArgumentMatches_ExcludesAssignedKeysIncludingAliases()
    {
        var command = new CommandWithArguments();
        var assigned = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Nickname"
        };

        var matches = CommandCompletion.GetArgumentMatches(command, string.Empty, assigned);

        Assert.DoesNotContain("Name", matches);
        Assert.DoesNotContain("Nickname", matches);
        Assert.Contains("Force", matches);
        Assert.Contains("F", matches);
    }

    [Fact]
    public void GetArgumentMatches_GenerateEarlyBoundClasses_IncludesAllDefinedArguments()
    {
        var command = new GenerateEarlyBoundClassesCommand();

        var matches = CommandCompletion.GetArgumentMatches(command, string.Empty);

        Assert.Contains("Out", matches);
        Assert.Contains("OutputFile", matches);
        Assert.Contains("Namespace", matches);
        Assert.Contains("ServiceContextName", matches);
        Assert.Contains("EntityNamesFilter", matches);
        Assert.Contains("GenerateGlobalOptionSets", matches);
        Assert.Contains("ToolPath", matches);
        Assert.Contains("Force", matches);
    }

    private sealed class TestCommand(string name) : IToolCommand
    {
        public string Name => name;
        public string Description => "Test command.";
        public string Usage => "Usage: Test-Command";

        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }
    }

    private sealed class CommandWithArguments : IToolCommand
    {
        public string Name => "Test-Args";
        public string Description => "Test args.";
        public string Usage => "Usage: Test-Args -Name <value>";

        [CommandArgument("Name", Aliases = new[] { "Nickname" })]
        [CommandArgument("Force", Aliases = new[] { "F" })]
        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }
    }

    private sealed class CommandWithPrefixAndContainsArgumentNames : IToolCommand
    {
        public string Name => "Test-Args-Prefix";
        public string Description => "Test args.";
        public string Usage => "Usage: Test-Args-Prefix -Name <value>";

        [CommandArgument("Name")]
        [CommandArgument("UserName")]
        public Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
        {
            return Task.FromResult(0);
        }
    }
}
