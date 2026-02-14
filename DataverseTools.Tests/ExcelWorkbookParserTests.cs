using DataverseTools.Core.Excel;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Spreadsheet;

namespace DataverseTools.Tests;

public class ExcelWorkbookParserTests
{
    [Fact]
    public void ParseFile_WithSheetNameAndSharedStrings_ParsesHeaderAndValues()
    {
        var filePath = CreateWorkbook();

        try
        {
            var parser = new ExcelWorkbookParser();
            var document = parser.ParseFile(filePath, new ExcelParseOptions
            {
                SheetName = "Accounts",
                StartRowNumber = 1,
                HasHeader = true
            });

            Assert.Equal("Accounts", document.SheetName);
            Assert.True(document.HasHeader);
            Assert.Equal(["name", "accountnumber"], document.Headers);
            Assert.Equal(2, document.Rows.Count);
            Assert.Equal("Contoso", document.Rows[0].Get<string>("name"));
            Assert.Equal("AC-1001", document.Rows[0].Get<string>("accountnumber"));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    [Fact]
    public void ParseFile_WithStartRowAndNoHeader_StartsAtSpecifiedRow()
    {
        var filePath = CreateWorkbook();

        try
        {
            var parser = new ExcelWorkbookParser();
            var document = parser.ParseFile(filePath, new ExcelParseOptions
            {
                SheetName = "Accounts",
                StartRowNumber = 3,
                HasHeader = false
            });

            Assert.False(document.HasHeader);
            Assert.Single(document.Rows);
            Assert.Equal(3, document.Rows[0].RowNumber);
            Assert.Equal("Fabrikam", document.Rows[0].Get<string>(0));
            Assert.Equal("AC-1002", document.Rows[0].Get<string>(1));
        }
        finally
        {
            File.Delete(filePath);
        }
    }

    private static string CreateWorkbook()
    {
        var filePath = Path.Combine(Path.GetTempPath(), $"dvt-excel-{Guid.NewGuid():N}.xlsx");

        using var document = SpreadsheetDocument.Create(filePath, DocumentFormat.OpenXml.SpreadsheetDocumentType.Workbook);
        var workbookPart = document.AddWorkbookPart();
        workbookPart.Workbook = new Workbook();

        var sharedStringPart = workbookPart.AddNewPart<SharedStringTablePart>();
        sharedStringPart.SharedStringTable = new SharedStringTable();

        var nameHeaderIndex = AddSharedString(sharedStringPart.SharedStringTable, "name");
        var accountNumberHeaderIndex = AddSharedString(sharedStringPart.SharedStringTable, "accountnumber");
        var contosoIndex = AddSharedString(sharedStringPart.SharedStringTable, "Contoso");
        var account1001Index = AddSharedString(sharedStringPart.SharedStringTable, "AC-1001");

        var accountsWorksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        accountsWorksheetPart.Worksheet = new Worksheet(new SheetData(
            new Row(
                CreateSharedStringCell("A1", nameHeaderIndex),
                CreateSharedStringCell("B1", accountNumberHeaderIndex))
            {
                RowIndex = 1
            },
            new Row(
                CreateSharedStringCell("A2", contosoIndex),
                CreateSharedStringCell("B2", account1001Index))
            {
                RowIndex = 2
            },
            new Row(
                CreateStringCell("A3", "Fabrikam"),
                CreateStringCell("B3", "AC-1002"))
            {
                RowIndex = 3
            }));

        var metaWorksheetPart = workbookPart.AddNewPart<WorksheetPart>();
        metaWorksheetPart.Worksheet = new Worksheet(new SheetData(
            new Row(CreateStringCell("A1", "Ignore")) { RowIndex = 1 }));

        var sheets = workbookPart.Workbook.AppendChild(new Sheets());
        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(accountsWorksheetPart),
            SheetId = 1,
            Name = "Accounts"
        });
        sheets.Append(new Sheet
        {
            Id = workbookPart.GetIdOfPart(metaWorksheetPart),
            SheetId = 2,
            Name = "Meta"
        });

        workbookPart.Workbook.Save();
        return filePath;
    }

    private static int AddSharedString(SharedStringTable table, string value)
    {
        var index = table.Elements<SharedStringItem>().Count();
        table.AppendChild(new SharedStringItem(new Text(value)));
        return index;
    }

    private static Cell CreateSharedStringCell(string reference, int sharedStringIndex)
    {
        return new Cell
        {
            CellReference = reference,
            DataType = CellValues.SharedString,
            CellValue = new CellValue(sharedStringIndex.ToString())
        };
    }

    private static Cell CreateStringCell(string reference, string value)
    {
        return new Cell
        {
            CellReference = reference,
            DataType = CellValues.String,
            CellValue = new CellValue(value)
        };
    }
}
