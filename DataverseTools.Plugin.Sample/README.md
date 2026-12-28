# DataverseTools Sample Plugin

This project demonstrates how to build an external tool module.

## Build

```powershell
dotnet build
```

## Load into CLI

Copy the built plugin DLL to `DataverseTools.Cli\bin\<configuration>\net10.0\plugins`.

The command made available by this plugin is:

- `Get-WhoAmI`
- `Import-AccountsFromCsv`
- `Import-AccountsFromExcel`
- `Export-AccountsToCsv`

## List import demo (CSV + Excel)

`Import-AccountsFromCsv` and `Import-AccountsFromExcel` import account rows from CSV and Excel respectively.

The sample command uses **upsert by `accountnumber`**:

- rows missing `name` or `accountnumber` are skipped
- existing `accountnumber` -> update matched account
- missing match -> create new account

Usage:

```text
Import-AccountsFromCsv -Path .\data\accounts.csv
Import-AccountsFromCsv -Path .\data\accounts.csv -Delimiter ;
Import-AccountsFromCsv -Path .\data\accounts-no-header.csv -HasHeader false
Import-AccountsFromExcel -Path .\data\accounts.xlsx
Import-AccountsFromExcel -Path .\data\accounts.xlsx -SheetName Accounts -StartRowNumber 2
Import-AccountsFromExcel -Path .\data\accounts.xlsx -SheetName Accounts -StartRowNumber 3 -HasHeader false
```

Arguments:

- `-Path` (required): source file path.
- `-HasHeader` (optional): defaults to `true`.
- `-Delimiter` (optional, CSV command): delimiter character. Defaults to `,`.
- `-SheetName` (optional, Excel command): worksheet name. If omitted, first worksheet is used.
- `-StartRowNumber` (optional, Excel command): 1-based start row. Default is `1`.

Blank rows and rows missing `name` or `accountnumber` are skipped and reported in import summary output.

Headers:

- `name` (required)
- `accountnumber` (required)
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


