using DataverseTools.Core.Import;

namespace DataverseTools.Tests;

public class DataverseImportValidationTests
{
    [Fact]
    public void EnsureRequiredColumns_NoHeader_DoesNotThrow()
    {
        DataverseImportValidation.EnsureRequiredColumns(
            hasHeader: false,
            headers: ["other"],
            requiredColumns: ["name"]);
    }

    [Fact]
    public void EnsureRequiredColumns_MissingRequiredColumn_Throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            DataverseImportValidation.EnsureRequiredColumns(
                hasHeader: true,
                headers: ["accountnumber"],
                requiredColumns: ["name"]));

        Assert.Contains("Missing required column: name", exception.Message);
    }

    [Fact]
    public void EnsureRequiredColumns_CaseInsensitiveMatch_DoesNotThrow()
    {
        DataverseImportValidation.EnsureRequiredColumns(
            hasHeader: true,
            headers: ["Name", "AccountNumber"],
            requiredColumns: ["name"]);
    }
}
