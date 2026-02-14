using DataverseTools.Core.Abstractions;
using DataverseTools.Core.Dataverse;

namespace DataverseTools.Tests;

public class EarlyBoundInspectorTests
{
    [Fact]
    public void GetContextTypes_WhenAssemblyPathMissing_ReturnsEmpty()
    {
        var inspector = new EarlyBoundInspector();
        var environment = new EnvironmentDefinition
        {
            Name = "dev",
            Url = "https://org.crm.dynamics.com",
            EarlyBoundAssemblyPath = Path.Combine(Path.GetTempPath(), "missing-assembly.dll")
        };

        var result = inspector.GetContextTypes(environment);

        Assert.Empty(result);
    }
}
