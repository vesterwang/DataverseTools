# DataverseTools Sample Plugin

This project demonstrates how to build an external tool module.

## Build

```powershell
dotnet build
```

## Load into CLI

Copy the built plugin DLL to `DataverseTools.Cli\bin\<configuration>\net8.0\plugins`.

The command made available by this plugin is:

- `Get-WhoAmI`
- `Import-AccountsFromCsv`
- `Import-AccountsFromExcel`
- `Export-AccountsToCsv`

## CSV import demo

`Import-AccountsFromCsv` demonstrates how plugin commands can use CSV helper classes to import records.

The sample command uses **upsert-like behavior by `accountnumber`**:

- no `accountnumber` -> create new account
- existing `accountnumber` -> update matched account
- missing match -> create new account

Usage:

```text
Import-AccountsFromCsv -Path .\data\accounts.csv
Import-AccountsFromCsv -Path .\data\accounts.csv -Delimiter ;
Import-AccountsFromCsv -Path .\data\accounts-no-header.csv -HasHeader false
Import-AccountsFromCsv -Path .\data\accounts.csv -UseUpsert false
```

`-UseUpsert` defaults to `true`. When set to `false`, rows always use create requests instead of upsert-by-`accountnumber`.

`-HasHeader` defaults to `true`. When set to `false`, the command maps columns by index:

- `0` = `name` (required)
- `1` = `accountnumber`
- `2` = `telephone1`
- `3` = `emailaddress1`
- `4` = `websiteurl`
- `5` = `description`

CSV headers:

- `name` (required)
- `accountnumber` (optional)
- `telephone1` (optional)
- `emailaddress1` (optional)
- `websiteurl` (optional)
- `description` (optional)

Example CSV:

```csv
name,accountnumber,telephone1,emailaddress1,websiteurl,description
Contoso Ltd,AC-1001,+1 555-0100,ops@contoso.com,https://contoso.com,Imported from CSV demo
Fabrikam Inc,AC-1002,+1 555-0101,hello@fabrikam.com,https://fabrikam.com,Imported from CSV demo
```

## Excel import demo (OpenXML)

`Import-AccountsFromExcel` imports from `.xlsx` using OpenXML parser classes in `DataverseTools.Core.Excel`.

Usage:

```text
Import-AccountsFromExcel -Path .\data\accounts.xlsx
Import-AccountsFromExcel -Path .\data\accounts.xlsx -SheetName Accounts -StartRowNumber 2
Import-AccountsFromExcel -Path .\data\accounts.xlsx -SheetName Accounts -StartRowNumber 3 -HasHeader false
Import-AccountsFromExcel -Path .\data\accounts.xlsx -UseUpsert false
```

Arguments:

- `-SheetName` (optional): worksheet name. If omitted, first worksheet is used.
- `-StartRowNumber` (optional): 1-based row number where parsing starts. Default is `1`.
- `-HasHeader` (optional): defaults to `true`.
- `-UseUpsert` (optional): defaults to `true`. When `true`, rows with `accountnumber` use upsert by `accountnumber`; when `false`, rows always use create.

Shared string cells are resolved through `SharedStringTablePart` automatically.

## CSV export demo (LINQ)

`Export-AccountsToCsv` uses a LINQ query against Dataverse to export **active accounts** to a CSV file.

Usage:

```text
Export-AccountsToCsv -Path .\data\active-accounts.csv
Export-AccountsToCsv -Path .\data\active-accounts.csv -Delimiter ;
Export-AccountsToCsv -Path .\data\active-accounts.csv -IncludeDescription true
```

Arguments:

- `-Path` (required): output CSV file path.
- `-Delimiter` (optional): CSV delimiter character. Defaults to `,`.
- `-IncludeDescription` (optional): defaults to `false`. When `true`, includes account `description` column in export output.
