# DataverseTools

Open source, PowerShell-style CLI for Dynamics 365 / Dataverse administrators.

## Who This Is For

DataverseTools is designed for advanced Dynamics 365 / Dataverse administrators and technical teams who prefer CLI-style operations over portal-only workflows.

It is especially useful when you need repeatable operational control that is hard to achieve in the Power Platform admin UI alone.

Key advantages:

- **Environment-first operations**: store, switch, and persist active DEV/TEST/PROD environment definitions with scriptable, repeatable administration workflows.
- **Interactive troubleshooting UIs**: Fast Search with SQL-style queries, Audit History Viewer with timeline mode, Metadata Explorer for schema discovery, and Security Role Matrix for privilege reviews.
- **Faster root-cause analysis**: queryable audit history, timeline view with event nodes, and field-level change details for rapid incident investigation.
- **Automation-ready command surface**: PowerShell-style (`Verb-Noun` with `-Parameter value`) commands for CI/CD pipelines, deployment scripts, and scheduled jobs.
- **Early-bound productivity**: generate/renew workflows and context discovery to reduce manual setup effort and improve developer velocity.
- **Cross-platform delivery**: publish profiles for Windows (x64/ARM64) and macOS (Intel/Apple Silicon) from the same codebase.
- **Low-friction extensibility**: add custom plugin commands without modifying core runtime or built-in command modules.

## Projects

- `DataverseTools.Cli` - interactive shell + command runner.
- `DataverseTools.Core` - runtime, config, Dataverse connectivity, built-in commands.
- `DataverseTools.Plugin.Sample` - sample external plugin (`Get-WhoAmI`).
- `DataverseTools.Tests` - core/runtime unit tests.
- `DataverseTools.Plugin.Tests` - plugin loading and sample plugin tests.

## Architecture Overview

```mermaid
graph TB
    subgraph CLI["CLI Layer"]
        Program["Program.cs<br/>Entry Point"]
    end
    
    subgraph Core["Core Runtime"]
        Runtime["CommandRuntime<br/>Input Parser & Dispatcher"]
        Context["CommandContext<br/>Config, Environment, State"]
    end
    
    subgraph Commands["Command Discovery"]
        Built["BuiltInModule<br/>Core Commands"]
        PluginLoader["Plugin Loader<br/>./plugins Directory"]
    end
    
    subgraph Operations["Command Implementations"]
        ICommand["IToolCommand"]
        CsvOps["CSV/Excel Operations"]
        AuditOps["Audit History Viewer"]
        FastSearch["Fast Search"]
        MetadataOps["Metadata Explorer"]
        OtherCmd["Other Commands"]
    end
    
    subgraph Dataverse["External Systems"]
        DvApi["Dataverse API"]

        Config["Configuration Store"]
    end
    
    Program -->|Initializes| Runtime
    Program -->|Provides| Context
    Runtime -->|Discovers| Built
    Runtime -->|Discovers| PluginLoader
    Built -->|Implements| ICommand
    PluginLoader -->|Implements| ICommand
    ICommand -->|Includes| CsvOps
    ICommand -->|Includes| AuditOps
    ICommand -->|Includes| FastSearch
    ICommand -->|Includes| MetadataOps
    ICommand -->|Includes| OtherCmd
    Context -->|Connects to| DvApi
    Context -->|Reads/Writes| Config
```

### Key Components

- **CLI** (`DataverseTools.Cli`) bootstraps configuration, logging, and the command runtime.
- **CommandRuntime** parses input and dispatches to `IToolCommand` implementations.
- **BuiltInModule** discovers built-in commands via reflection over `DataverseTools.Core`.
- **Plugin System** loads external commands from `./plugins` via `IToolModule` or `IToolCommand`.
- **CommandContext** provides access to configuration, environment state, and Dataverse connections.

## Prerequisites (.NET SDK)

DataverseTools targets .NET 10 (`net10.0`).

- To build from source, install the **.NET 10 SDK** or a newer SDK that supports targeting `net10.0`.
- To run the CLI or tests, install the **.NET 10 runtime**. The .NET 10 SDK includes it.
- Optional/legacy note: **.NET Framework** applies to Windows-only legacy apps and is **not required** to build or run this repository.

### Windows

1. Install the .NET 10 SDK:
    - https://dotnet.microsoft.com/en-us/download/dotnet/10.0
2. (Optional) If you also maintain legacy .NET Framework apps, install/update .NET Framework Developer Pack:
    - https://dotnet.microsoft.com/en-us/download/dotnet-framework

Verify installation:

```powershell
dotnet --version
dotnet --list-sdks
```

### macOS

1. Install the .NET 10 SDK:
    - https://dotnet.microsoft.com/en-us/download/dotnet/10.0

2. Add `dotnet` to `PATH` if needed (depends on installer and shell profile).

Verify installation:

```bash
dotnet --version
dotnet --list-sdks
```

## Quick Start

1. Clone the repo:

```bash
git clone https://github.com/vesterwang/DataverseTools.git
cd DataverseTools
```

2. Open the project in VS Code:

```bash
code .
```

3. Press `F5` to run/debug the CLI.

4. In the interactive shell, run:

```text
List-Command
```

This lists all available built-in and plugin commands.

Interactive shell tips:

- Use Left/Right arrows to move the cursor while editing.
- Press Tab to autocomplete command names, argument names, and config-backed argument values (for example environment names, disabled command names, and scheduled task ids).
- Press Ctrl+R for reverse history search.
- Press Ctrl+C to cancel the current input and return to the prompt (or interrupt a running command).

## Run and Debug in VS Code

### Recommended Extensions

For coding and testing in VS Code, install:

- `ms-dotnettools.csharp` - C# language support, navigation, diagnostics, and debugging.
- `ms-dotnettools.csdevkit` - enhanced .NET project tooling and test experience.
- `ms-dotnettools.vscode-dotnet-runtime` - auto-acquire required .NET runtimes for VS Code tools.
- `connor4312.nodejs-testing` - discover/run `node:test` files in Test Explorer.
- `hbenl.vscode-test-explorer` (optional) - unified Test Explorer UI if needed.

### Run from terminal

Use the integrated terminal in VS Code:

```powershell
dotnet build DataverseTools.sln
dotnet run --project DataverseTools.Cli
```

### Debug with F5

This repo includes preconfigured debug settings in `.vscode/launch.json` and `.vscode/tasks.json`.

1. Open **Run and Debug** (`Ctrl+Shift+D`).
2. Choose one launch profile:
	- `DataverseTools CLI (Interactive)`
	- `DataverseTools CLI (Connect-Environment)`
	- `DataverseTools CLI (Prompt Command)`
3. Press `F5`.

When you press `F5`, VS Code runs the pre-launch build task first:

```text
dotnet build DataverseTools.sln
```

### Recommended breakpoints

- Connection/auth flow: `DataverseTools.Core/Dataverse/DataverseConnectionFactory.cs`
- Command parsing/execution: `DataverseTools.Core/Runtime/CommandRuntime.cs`
- Built-in command behaviors (connect, generate, renew): `DataverseTools.Core/Commands/BuiltInModule.cs`

### Debugging command examples

Interactive session commands:

```text
Use-Environment -Name dev
Connect-Environment
Generate-EarlyBoundClasses -Out .\generated\EarlyBound.cs -Namespace Contoso.Model -ServiceContextName ContosoContext -EntityNamesFilter account,contact -GenerateGlobalOptionSets -Force
Renew-EarlyBoundClasses
```

3. Add an environment:

```text
Add-Environment -Name dev -ConnectionString "AuthType=ClientSecret;Url=https://org.crm.dynamics.com;ClientId=...;ClientSecret=...;TenantId=..."
```

4. Set active environment and connect:

```text
Use-Environment -Name dev
Connect-Environment
```

`Use-Environment` also saves the selected environment as default, so the next CLI session starts with that environment active.

5. Check early-bound registration:

```text
Get-EarlyBoundInfo
```

6. Generate/Renew early-bound classes with CrmSvcUtil:

```text
Generate-EarlyBoundClasses -Out .\generated\EarlyBound.cs -Namespace Contoso.Dataverse.Model -ServiceContextName ContosoContext -Force
```

After a successful generation, arguments are saved to the active environment profile so admins can renew with:

```text
Renew-EarlyBoundClasses
```

Use `List-Command` to list built-in + plugin commands.

## Command Management

When the command catalog grows, use these management commands:

- `Get-Help -Name <Verb-Noun>` - shows command details (name/category/description/usage), including `Aliases:` when available; accepts command name or alias.
- `List-Command [-Category <name>] [-Name <text>] [-IncludeDisabled <true|false>]` - lists command name and description with optional filters; disabled commands are shown only when `-IncludeDisabled true`, inside their categories, with strikethrough name styling.
- `Disable-Command -Name <Verb-Noun>` - disables a command and removes it from active command list.
- `Enable-Command -Name <Verb-Noun>` - re-enables a previously disabled command.
- `Open-FastSearch` - opens an interactive fast-search UI where admins can enter SQL-style queries and browse paginated results.
- `Open-MetadataExplorer` - opens an interactive metadata explorer UI for searching tables and columns with detailed column attributes.
- `Open-SessionLog` - opens the latest CLI session log file from `./logs` using your system default app.
- `Open-SessionLogFolder` - opens the `./logs` folder in your system file explorer.
- `Open-ConfigFile` - opens `dataverse.tools.json` in your system default app/editor.
- `Clear-Console` - clears current console output (alias: `Clear`).
- `Open-SecurityRoleMatrix` - opens an interactive matrix of role privileges by table/task for audit reviews.
- `Open-AuditHistoryViewer` - opens an interactive audit history UI with SQL-style search results on the left and record timeline details on the right.

Disabled commands are persisted in `dataverse.tools.json` and stay disabled in future sessions.

Command typo handling:

- if one close command name is found, DataverseTools auto-routes to that command
- if multiple close matches exist, DataverseTools prints suggestions (Git-style) so you can choose the intended command

## Fast Search

![Fast Search UI](docs/images/Fast-Search.png)

Use `Open-FastSearch` for interactive ad-hoc query exploration with a Windows UI (opened in your default browser), SQL-style input, and pagination.

Usage:

```text
Open-FastSearch
```

Inside the UI, enter SQL-style queries such as:

```text
SELECT name,createdon FROM account WHERE statecode = 0 ORDER BY createdon DESC
SELECT contact.fullname, account.name FROM contact INNER JOIN account ON account.primarycontactid = contact.contactid WHERE account.statecode = 0 ORDER BY account.name ASC
FROM opportunity o INNER JOIN account a ON a.accountid = o.parentaccountid SELECT a.name AS "Account Name", SUM(o.estimatedvalue) AS "Total Estimated Value", COUNT(o.opportunityid) AS "Opportunity Count" WHERE o.statecode = 0 GROUP BY a.name ORDER BY a.name ASC
```

Then use the UI controls: `Search`, `Prev`, `Next`, `Jump to page`, sortable column headers, `Export CSV`, `New Query`, `Save Query`, `Open Query`, or `Close`.
`Save Query` opens a file-save dialog (for `.sql`/`.txt`) so you can store a query file, and `Open Query` opens a file picker to load a query file back into the editor.
`Save Query` and `Export CSV` are enabled only after a search returns results.
Use the top-right `-` or `+` button near the query editor to collapse/expand the query section and maximize data review space.

**Note:** Lookup and option set columns display both the display name and ID/value (e.g., `User Access via Web | 64` or `Account Name | {GUID}`), making it easy to filter or look up records without needing to switch to Power Apps.

Enable `Show translated query` to display the exact Dataverse query (FetchXML) translated from your SQL-style input for easier troubleshooting.

### IntelliSense & Auto-Completion

The Monaco editor provides intelligent code assistance based on Dataverse metadata:

- **Table & Column IntelliSense** - Metadata-aware suggestions for tables and columns in `FROM`, `INNER JOIN`, `ON`, `SELECT`, `WHERE`, `GROUP BY`, and `ORDER BY` clauses
- **Alias-Aware Field Suggestions** - Context-aware field completion (e.g., `a.accountid` with proper alias handling)
- **Tab Completion** - Press `Tab` to auto-complete and replace the typed token (e.g., typing `a.` and pressing Tab suggests `a.accountid`)
- **Aggregate Snippets** - Built-in suggestions for aggregate functions: `COUNT`, `SUM`, `AVG`, `MIN`, `MAX`

## Metadata Explorer
![Metadata Explorer UI](docs/images/Metadata-Explorer.png)

Use `Open-MetadataExplorer` to open an interactive browser UI focused on Dataverse tables and columns. It is optimized for admin workflows where you need to quickly locate tables/columns and inspect column attributes in one place.

Usage:

```text
Open-MetadataExplorer
```

Inside the UI, you can:

- choose a solution from a picklist to load tables and columns for that solution only
- search by logical/display/schema names for tables and columns
- use advanced search syntax:
- `account,contact` means account OR contact
- `!acc` excludes values containing `acc`
- `%ount` matches values ending with `ount`
- `!%ount` excludes values ending with `ount`
- `^acc` matches values starting with `acc`
- `=account` matches exact value `account`
- combine clauses with spaces for AND behavior (for example `account !%archive`)
- switch focus mode between tables only, columns only, or both
- use the top-right `-` or `+` button to collapse/expand the search toolbar area for more workspace
- browse matched tables in the left panel with column match counts
- inspect the selected table's column attributes (type, choices, required level, searchable/custom/read/create/update flags, max length, description)
- expand `Choices` cells when needed for large option sets (collapsed by default to keep the grid readable)
- open the selected table directly in Power Apps from the table detail link

## Security Role Matrix
![Security Matrix Role UI](docs/images/Security-Role-Matrix.png)

Use `Open-SecurityRoleMatrix` to open a browser UI that organizes security role privileges as `Security Role -> Table/Area -> Privilege`, with role comparison support.

Usage:

```text
Open-SecurityRoleMatrix
```

Inside the UI, you can:

- select a solution first (lazy loading), then browse only security roles included in that solution
- use search scope indicator (`Search: Security roles` or `Search: Tables`) and filter accordingly
- in `Search: Tables` mode, only roles that define matched tables are shown, and detail panels only show matched tables
- check 2 to 4 roles and click `Compare` to run side-by-side multi-role diff
- review compare results organized by table with role-name column headers and explicit diff status
- privilege depth labels follow Power Apps terms (`None`, `User`, `Business Unit`, `Parent: Child Business Units`, `Organization`)
- open selected/compare security roles in Power Apps from direct role editor links
- reload matrix data after role updates

## Audit History Viewer
![Audit History View UI 1](docs/images/Audit-History-Viewer-1.png)
![Audit History View UI 2](docs/images/Audit-History-Viewer-2.png)

Use `Open-AuditHistoryViewer` to open a browser UI for faster audit investigation workflows.

Usage:

```text
Open-AuditHistoryViewer
```

Inside the UI, you can:

- use a multi-line query editor with `FROM`-first syntax and metadata-backed intellisense (for example `FROM contact ...`)
- when typing a source qualifier (for example `a.`), field suggestions are alias-aware (for example `a.accountid`) and `Tab` completion replaces the typed token
- use query toolbar actions similar to Fast Search (`New Query`, `Save Query`, `Open Query`, `Select an example`, `Insert Example`, `Search`)
- use the top-right `-` or `+` button near the query editor to collapse/expand the query section for more review space
- select up to 10 fields in the query editor (`SELECT *` is not supported)
- click `Search` to lazy-load paged results in the left panel (results are not auto-loaded on initial open)
- review selected query fields in a sortable search-results table (click column headers to sort)
- select a result row and load all audits for that record in the right panel (ordered by date descending)
- when querying `FROM audit`, select a row to load `RetrieveAuditDetails` output in the right detail panel for that audit record
- filter right-panel history by event and switch between list and timeline views
- for delete audits, use `Restore` in the right panel to restore the deleted record after confirmation
- in timeline mode, review connected event nodes with event-specific icons and click a node to load detailed audit changes
- inspect changed fields using expanded detail sections (old/new values)

## Batch Jobs

Run multiple commands from a script file using:

- `Invoke-Batch -Path <scriptPath> [-ContinueOnError <true|false>] [-WhatIf <true|false>]`

Script format:

- one command per line
- blank lines are ignored
- lines starting with `#` are comments

Example script (`.\jobs\deploy.txt`):

```text
# deploy from dev
Use-Environment -Name dev
Connect-Environment
Deploy-Solution -UniqueName contoso_core -Source dev -Destination test -Managed true -Path .\export\contoso_core_managed.zip
```

Run examples:

```text
Invoke-Batch -Path .\jobs\deploy.txt
Invoke-Batch -Path .\jobs\deploy.txt -ContinueOnError true
Invoke-Batch -Path .\jobs\deploy.txt -WhatIf true
```

## Scheduled Tasks

Schedule any registered command to run in the background:

- `Add-Task -Command <commandLine> [-Name <taskName>] [-RunAt <dateTime>] [-DelaySeconds <seconds>] [-IntervalMinutes <minutes>]`
- `Get-Task [-Id <taskId>] [-Status <Pending|Running|Completed|Canceled|Failed>]`
- `Cancel-Task -Id <taskId>`
- `Invoke-Task -Id <taskId>`
- `Remove-Task -Id <taskId>`

Examples:

```text
# run once after 5 minutes
Add-Task -Name nightly-workspace-export -Command "Export-SolutionWorkspace -Solution contoso_core" -DelaySeconds 300

# run every 30 minutes
Add-Task -Name heartbeat -Command "List-Environment" -IntervalMinutes 30

# inspect and manage
Get-Task
Cancel-Task -Id <taskId>
Invoke-Task -Id <taskId>
Remove-Task -Id <taskId>
```

## Metadata Comparison

Use `Open-SchemaCompare` for an interactive, read-only browser comparison. Pass two configured environment names; no active environment is required.

```text
Open-SchemaCompare -Env1 dev -Env2 test
```

Type a display name or logical name into either table dropdown to find a table. Select tables independently, or use **Select matching table on right** to pick the same logical name. Click **Compare** to see published columns (including data types, required levels, lookup targets, and choice values) and relationships side by side, with separate **Type**, **Display Name**, and **Schema Name** columns. **Display Name** shows the original Env1 label, or the Env2 label for an Env2-only row. Label changes are shown in the environment detail cells. Display labels use the language returned by each connection.

Under **Item Type**, select **Column**, **Relationship**, or both. Each item occupies one row, with its properties grouped under the two environment headings. Toggle the color-coded summary tabs to combine result statuses. **Changed** and both **Only in** tabs are selected by default; select **Unchanged** as well to include matching items. Each tab matches its row color and counts the selected item types before applying status and name filters. **Export CSV** downloads the currently displayed rows with the same filters and columns. Close the viewer or press `Ctrl+C` to stop the command.

Use **Display Name** and **Schema Name** to search either side of the results by partial text, without matching case. Use **Name mismatch** to find columns across environments that share an exact display name but have different schema names, or share an exact schema name but have different display names. For paired rows, the filter compares only the two columns shown on that row. For one-sided rows, it looks for a matching name on a different column in the other environment. Results start in ascending display-name order, keeping matching labels together without merging rows. Click the **Display Name** or **Schema Name** column heading to sort, and click it again to reverse the order. The CSV follows the displayed order.

Use `Compare-Metadata` to compare selected object metadata across two environments.

Usage:

```text
Compare-Metadata -Object <entity|optionset|webresource|securityrole|environmentvariable> -Name <logicalName> -Source <name> -Target <name>
```

Example:

```text
Compare-Metadata -Object entity -Name account -Source dev -Target test
```

## ER Diagram Viewer (Demo)
![ER Diagram Viewer UI](docs/images/Er-Diagram-Viewer.png)

Open an interactive HTML entity relationship diagram for entities and relationships included in one solution.
The viewer uses a star/radial layout, supports zoom/pan, drag-to-rearrange entities, and lazy loading to improve initial performance: solutions are loaded on-demand when the page opens, and entity fields are loaded only when an entity is expanded. It supports search by entity name or loaded field name, `Reset Layout`, and `Export Diagram` to export the current view as PNG with a save-file picker.
The header includes environment name + URL. The top control bar includes solution selection and actions (`Load Diagram`, `Fit to Screen`, `Reset Layout`, `Export Diagram`, `Close`). The bottom workspace is split into an entity list pane (left: filter/search/select controls) and a diagram pane (right) with a loading/progress indicator while data and layout are prepared.

Usage:

```text
Open-ErDiagramViewer
```

Use the UI to select the solution and toggle relationship labels before loading the diagram.

## Solution Management

Manage Dataverse solutions with these commands:

- `List-Solution [-Name <solutionName>]` - lists solutions in the active environment and optionally filters by solution name.
- `Get-Solution -UniqueName <name>` - shows one solution by unique name.
- `Open-SolutionSettings` - opens a browser where you choose a solution to review its environment variables, connection references, deletion dependencies, and possible duplicates, or generate a deployment settings template.
- `Export-SolutionWorkspace -Solution <name> [-ZipOutputFolder <folder>] [-UnpackOutputFolder <folder> [-OverwriteUnpackedFiles]]` - exports version-tagged managed and unmanaged ZIPs for an unmanaged source solution, or only a managed ZIP for a managed source solution. It unpacks only the package matching the source solution type, creates `jsconfig.json` when missing for Xrm IntelliSense, generates `webresources.manifest.json` for local web resource sync, generates `components/*` JSON from `customizations.xml` (including `AppModuleSiteMaps` named from localized description), normalizes GUID-like artifact names, applies file extensions to `WebResources` based on Dataverse web resource type, creates `index.html` with a solution summary section (version, last updated timestamp, export timestamp, environment, clickable environment URL, and solution identifiers), a component-type table of contents, links to local files, and an `Open Power Apps` link to the solution page (`https://make.powerapps.com/environments/<environmentId>/solutions/<solutionId>` when environment id is resolvable), and opens the index page automatically in your default browser.
- `Sync-WebResources -Solution <name>` - finds `./solutions/<activeEnvironment>/<solution>/webresources.manifest.json`, asks users to run `Export-SolutionWorkspace` first when the backup folder or manifest is missing, previews new/updated/deleted local web resources against Dataverse, asks for inline confirmation, creates/updates/deletes resources, removes successfully deleted resources from the manifest, and publishes changed resources.
- `Import-Solution -Path <zipPath> [-OverwriteUnmanagedCustomizations <true|false>] [-PublishWorkflows <true|false>] [-HoldingSolution <true|false>]` - imports a solution package.
- `Deploy-Solution -UniqueName <name> -Source <sourceEnv> -Destination <destinationEnv> [-Managed <true|false>] [-Path <exportZipPath>]` - exports from source and imports to destination.

Examples:

```text
List-Solution
List-Solution -Name core
Get-Solution -UniqueName contoso_core
Open-SolutionSettings
Export-SolutionWorkspace -Solution contoso_core
Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder '.\backups\zip files' -UnpackOutputFolder '.\workspaces\contoso_core'
Sync-WebResources -Solution contoso_core
Import-Solution -Path .\export\contoso_core.zip
Deploy-Solution -UniqueName contoso_core -Source dev -Destination test -Managed true -Path .\export\contoso_core_managed.zip
```

For example, exporting unmanaged `contoso_core` version `1.0.0.21` from `dev` saves
`contoso_core_1_0_0_21_unmanaged.zip` and `contoso_core_1_0_0_21_managed.zip` under `./solutions/dev/`.

The two folders can be overridden independently with absolute paths or paths relative to the current directory. Paths can be enclosed in single or double quotes. By default, ZIPs go to `./solutions/<activeEnvironment>/` and the unpacked workspace goes to `./solutions/<activeEnvironment>/<solution>/`. An explicit `-UnpackOutputFolder` must be new or empty unless you pass `-OverwriteUnpackedFiles`. Keep the ZIP folder outside the unpack folder. `Sync-WebResources` still looks in the default workspace location.

To re-export into a non-empty custom workspace, add `-OverwriteUnpackedFiles`:

```text
Export-SolutionWorkspace -Solution contoso_core -ZipOutputFolder '.\backups\zip files' -UnpackOutputFolder '.\workspaces\contoso_core' -OverwriteUnpackedFiles
```

This replaces files produced by the new export at matching paths. It preserves any existing `jsconfig.json` and does not delete files absent from the new export, including files left by earlier exports.

### Solution settings

`Open-SolutionSettings` takes no parameters. Choose a solution from the active environment in the browser's **Solution** dropdown to load its review.
The browser shows separate environment variable definition and connection reference tables,
including display names, schema/logical names, IDs, types, managed status, and expandable dependency
details. Expand a dependency count to see object names, links where available, and statuses.
If an object cannot be resolved, the review shows its component type and ID instead.

- Both lists start collapsed. Click a list heading to expand or collapse it.
- Click **Generate deployment settings template** to download `<solution>.deployment-settings.json`.
  The JSON contains `EnvironmentVariables` (`SchemaName`, blank `Value`) and `ConnectionReferences`
  (`LogicalName`, blank `ConnectionId`, source `ConnectorId`). Fill in target-environment values and
  connection IDs before deployment; update connector IDs for target-specific custom connectors.
  Generation works for managed and unmanaged solutions and does not read or export current/default
  variable values or source connection IDs.
- Click **Component**, **Type**, or **Dependencies** to sort either table. Type shows the
  variable's data type or the connection reference's connector. Unknown values sort last.
- Dependencies are retrieved using Dataverse `RetrieveDependenciesForDelete`, across the
  environment rather than only the selected solution. These are deletion-blocking dependencies,
  not a list of components the item itself requires.
- **Delete** appears only for unmanaged items with a successful dependency check returning zero
  dependencies. Managed solutions are read-only; dependency lookup errors block deletion.
- Each deletion requires confirmation and rechecks solution membership, managed status, and
  dependencies on the server. Dataverse still enforces privileges and final dependency checks.
- **Deletion is permanent and environment-wide**, affecting every solution containing the item.
  It does not merely remove solution membership. Back up/export the solution before cleanup.
  Environment variable values are not displayed or separately deleted by this tool.
- Possible duplicates have the same nonblank, trimmed display name, case-insensitively, within
  the same component type in the selected solution. This is a review hint, not proof that
  settings or connections are interchangeable. There is no automatic or bulk deletion.
- The review scans published and unpublished JavaScript web resources in the selected solution for
  literal environment-variable schema names and definition IDs (case-insensitive). See **Possible JavaScript references**
  under Dependencies for matches. Links open the published JavaScript file, not the editor.
  For a draft or an unpublished-only resource, open it from the solution's Web resources list in Power Apps.
  Matches can be in comments or strings; dynamic references and resources outside the solution are not detected.
  The dependency column still sorts by the Dataverse count.
- A JavaScript match or incomplete scan blocks environment-variable deletion. The server repeats
  the scan before deleting. Zero tracked dependencies and zero JavaScript matches do **not** guarantee that an item is unused.
- Use **Refresh review** after changes; close the UI or press Ctrl+C to stop the local server.

Web resource workflow:

```text
Export-SolutionWorkspace -Solution contoso_core
# edit files under .\solutions\dev\contoso_core\WebResources
Sync-WebResources -Solution contoso_core
```

With the default unpack location, `Export-SolutionWorkspace` creates `./solutions/jsconfig.json` only if it does not already exist. With `-UnpackOutputFolder`, it creates the config in that workspace instead. The generated config enables `@types/xrm` and includes `**/*.js` for Dataverse/Xrm IntelliSense in VS Code.

`webresources.manifest.json` keeps only the fields users maintain:

```json
{
  "Resources": [
    {
      "Name": "contoso_/scripts/account.js",
      "File": "WebResources/account.js",
      "DisplayName": "Account Script"
    }
  ]
}
```

## Organization Settings Management

Manage OrgDBOrgSettings entries stored on the Dataverse `organization` table.

- `List-OrganizationSetting` - lists OrgDBOrgSettings keys and values.
- `Get-OrganizationSetting -Name <settingName>` - gets one OrgDBOrgSettings value.
- `Update-OrganizationSetting -Name <settingName> -Value <settingValue>` - updates or adds one OrgDBOrgSettings value.

Examples:

```text
List-OrganizationSetting
Get-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid
Update-OrganizationSetting -Name CreateSPFoldersUsingNameandGuid -Value false
```

## Troubleshooting Connection Issues

- Keep the full `-ConnectionString` value inside quotes.
- Avoid leading spaces before keys (for example use `RedirectUri=...`, not ` RedirectUri=...`).
- For `AuthType=OAuth`, include a complete auth set (`ClientId/AppId`, `RedirectUri`, and either `Username+Password` or modern app auth).
- For interactive popup auth, use loopback redirect URI: `http://localhost`.
- If connection fails, `Connect-Environment` now prints SDK error details and missing-field hints.

### Supported Authentication Types

DataverseTools supports all Microsoft Dataverse authentication types. Use `Url` or `ServiceUri` interchangeably (normalized to `ServiceUri` internally).

#### OAuth - Interactive Browser Login (Recommended for Development)

```text
AuthType=OAuth;Url=https://org.crm.dynamics.com;ClientId=YOUR_APP_ID;RedirectUri=http://localhost;LoginPrompt=Always
```

If `AuthType=OAuth` is used without `Password`, `ClientSecret`, or certificate thumbprint, DataverseTools automatically forces interactive popup login.

#### OAuth - Username/Password (Legacy)

```text
AuthType=OAuth;Url=https://org.crm.dynamics.com;Username=user@tenant.onmicrosoft.com;Password=***;ClientId=YOUR_APP_ID;RedirectUri=http://localhost
```

#### ClientSecret - Service Principal (Recommended for Production)

```text
AuthType=ClientSecret;ServiceUri=https://org.crm.dynamics.com;ClientId=YOUR_APP_ID;ClientSecret=YOUR_SECRET;TenantId=YOUR_TENANT_ID
```

**Requirements:**
- Service principal registered in Entra ID (Azure AD)
- Application user created in Dataverse with appropriate security roles
- Client secret generated and not expired

#### Certificate - Certificate-based Authentication (Recommended for Production)

Using simple thumbprint:
```text
AuthType=Certificate;ServiceUri=https://org.crm.dynamics.com;ClientId=YOUR_APP_ID;Thumbprint=YOUR_CERT_THUMBPRINT;TenantId=YOUR_TENANT_ID
```

Using certificate store:
```text
AuthType=Certificate;ServiceUri=https://org.crm.dynamics.com;ClientId=YOUR_APP_ID;CertificateStoreName=My;CertificateThumbprint=YOUR_CERT_THUMBPRINT;TenantId=YOUR_TENANT_ID
```

**Requirements:**
- Certificate installed in Windows certificate store with private key
- Service principal configured with certificate in Entra ID
- Application user created in Dataverse

#### AD - Active Directory (On-premises only)

```text
AuthType=AD;Url=http://onprem-server:5555/OrgName;Domain=CONTOSO;Username=serviceaccount;Password=YOUR_PASSWORD
```

**For integrated Windows authentication (current user):**
```text
AuthType=AD;Url=http://onprem-server:5555/OrgName
```

#### IFD - Internet-Facing Deployment (On-premises only)

```text
AuthType=IFD;Url=https://org.contoso.com;Domain=CONTOSO;Username=user;Password=YOUR_PASSWORD
```

#### Office365 - Legacy Authentication

```text
AuthType=Office365;Url=https://org.crm.dynamics.com;Username=user@tenant.onmicrosoft.com;Password=YOUR_PASSWORD
```

**Note:** Office365 auth type is deprecated. Use OAuth for modern Dataverse environments.


## Configuration

The CLI creates `dataverse.tools.json` in the current working directory. A starter config is included in `dataverse.tools.sample.json`.

Environment authentication is configured via `connectionString` (individual auth fields are no longer used in environment config).

Open the configuration file with:

```text
Open-ConfigFile
```

## Command Logging

Each CLI session now writes command logs to `./logs` in the current working directory:

- file pattern: `dataverse-tools-yyyyMMdd-HHmmss.log`
- includes command input lines and command output lines
- output lines are timestamped to help with action tracking

Open the latest session log with:

```text
Open-SessionLog
```

Open the session logs folder with:

```text
Open-SessionLogFolder
```

Clear current console output with:

```text
Clear-Console
Clear
```

## Plugin Model

Drop plugin DLLs into `plugins` under the current working directory.

Plugin discovery supports both patterns:

- explicit modules: any type implementing `IToolModule` is auto-loaded.
- type-based commands: if no module type is found, any type implementing `IToolCommand` in the plugin assembly is auto-discovered.

See `docs/EXTENDING.md` and `DataverseTools.Plugin.Sample`.

Sample plugin export command:

```text
Export-AccountsToCsv -Path .\exports\active-accounts.csv
Export-AccountsToCsv -Path .\exports\active-accounts.csv -IncludeDescription true
Import-AccountsFromCsv -Path .\data\accounts.csv
Import-AccountsFromExcel -Path .\data\accounts.xlsx
```

The sample plugin includes separate CSV and Excel import commands and supports row skipping by returning `null` from `BuildImportRequestAsync`.

## Create Plugin Commands

Use plugins when you want custom commands without modifying built-in command code.

1. Create a plugin project and reference `DataverseTools.Core`:

```powershell
dotnet new classlib -n DataverseTools.Plugin.MyTools -f net10.0
dotnet add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj reference DataverseTools.Core/DataverseTools.Core.csproj
dotnet sln DataverseTools.sln add DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj
```

2. Add a command class in your plugin project (for example `Commands/GetPluginHealthCommand.cs`):

```csharp
using DataverseTools.Core.Runtime;
using Microsoft.PowerPlatform.Dataverse.Client;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Client;

namespace DataverseTools.Plugin.MyTools.Commands;

public sealed class GetPluginHealthCommand : IToolCommand
{
    public string Name => "Get-PluginHealth";
    public string Description => "Checks plugin wiring, environment connectivity, and optionally queries a specific entity.";
    public string Usage => "Usage: Get-PluginHealth -EntityName <logicalName> [-IncludeInactive <true|false>]";
    public bool SuppressProgressIndicator => false;  // Show progress for long operations (default)
    public bool RequiresActiveEnvironment => true;   // Command needs an environment connection (default)

    [CommandArgument("EntityName", Required = true)]
    [CommandArgument("IncludeInactive", ValueType = typeof(bool))]
    public async Task<int> ExecuteAsync(CommandContext context, IReadOnlyDictionary<string, string> arguments, CancellationToken cancellationToken)
    {
        // Get required argument
        arguments.TryGetValue<string>(out var entityName, "EntityName");

        // Get optional argument with default value
        var includeInactive = arguments.TryGetValue<bool>(out var includeInactiveValue, "IncludeInactive") && includeInactiveValue;

        var environment = context.GetActiveEnvironment();
        if (environment is null)
        {
            await context.Output.WriteLineAsync("No active environment selected.");
            return 1;
        }

        await context.Output.WriteLineAsync($"Plugin healthy. Active environment: {environment.Name}");

        // Connect to Dataverse and query using LINQ
        ServiceClient connection = await context.GetOrCreateConnectionAsync(cancellationToken);
        var serviceContext = new OrganizationServiceContext(connection);
        
        var query = from entity in serviceContext.CreateQuery(entityName)
                    orderby entity["createdon"] descending
                    select entity;

        if (!includeInactive)
        {
            query = from entity in query
                    where entity["statecode"] != null && entity["statecode"].Equals(new OptionSetValue(0))
                    select entity;
        }

        var results = query.Take(5).ToArray();
        
        await context.Output.WriteLineAsync($"Found {results.Length} {entityName} record(s) (IncludeInactive: {includeInactive})");
        
        return 0;
    }
}
```

Command properties:

- **`SuppressProgressIndicator`** - Set to `true` for UI commands or quick operations that shouldn't show elapsed time messages. Default: `false`.
- **`RequiresActiveEnvironment`** - Set to `false` for commands that don't need a Dataverse environment (e.g., `List-Command`, `Add-Environment`). Default: `true`.

Argument attributes:

- **`[CommandArgument("Name", Required = true)]`** - Declares a required argument. The runtime validates presence before calling `ExecuteAsync`.
- **`[CommandArgument("Name", ValueType = typeof(bool))]`** - Declares an optional argument with type validation (supports `bool`, `int`, etc.).
- **`arguments.TryGetValue<T>(out var value, "Name")`** - Retrieves argument value. Returns `false` if argument is missing or invalid.

3. Build and deploy plugin DLL:

```powershell
dotnet build DataverseTools.Plugin.MyTools/DataverseTools.Plugin.MyTools.csproj
Copy-Item DataverseTools.Plugin.MyTools/bin/Debug/net10.0/DataverseTools.Plugin.MyTools.dll .\plugins\
```

4. Start CLI and verify command discovery:

```text
List-Command -Category Plugins.Commands
Get-PluginHealth -EntityName account
Get-PluginHealth -EntityName contact -IncludeInactive true
```

Notes:

- You can expose commands through `IToolModule` or rely on type-based `IToolCommand` discovery.
- For Dataverse access inside plugin commands, use `await context.GetOrCreateConnectionAsync(cancellationToken)`.
- See `docs/EXTENDING.md` and `DataverseTools.Plugin.Sample` for additional patterns.

## AI Friendly Development

This repo includes an AI-first command authoring workflow.

- AI workflow and reusable prompt template: `docs/AI_COMMAND_WORKFLOW.md`
- Repo-specific AI coding instructions: `.github/copilot-instructions.md`

Use these docs so contributors can ask AI to create new commands consistently with tests and docs updates.

## CrmSvcUtil Command

`Generate-EarlyBoundClasses` runs `CrmSvcUtil.exe` against the active environment.

The command saves the last successful argument set (`OutputFile`, `Namespace`, `ServiceContextName`, `EntityNamesFilter`) for the active environment in `dataverse.tools.json`.
`ToolPath` is saved globally as `earlyBoundToolPath` (shared by all environments).

Parameters:

- `-Out` (required): output `.cs` file path (CrmSvcUtil-style).
- `-ToolPath` (optional): full path to `CrmSvcUtil.exe`.
- `-Namespace` (optional): generated namespace.
- `-ServiceContextName` (optional): service context class name.
- `-EntityNamesFilter` (optional): comma-separated entity logical names.
- `-GenerateGlobalOptionSets` (optional): include global option set classes.
- `-Force` (optional): overwrite existing output file.

Connection behavior:

- For `AuthType=OAuth` interactive login (no `Password`, `ClientSecret`, or certificate thumbprint), DataverseTools normalizes the connection string for CrmSvcUtil by setting `LoginPrompt=Always` and ensuring `RedirectUri=http://localhost`.

Example with explicit tool path:

```text
Generate-EarlyBoundClasses -ToolPath "C:\Tools\CrmSdk\CrmSvcUtil.exe" -Out .\generated\EarlyBound.cs -Namespace Contoso.Dataverse.Model -ServiceContextName ContosoContext -EntityNamesFilter account,contact -GenerateGlobalOptionSets -Force
```

If `-ToolPath` is not supplied, DataverseTools tries these locations in order:

- `CRM_SVC_UTIL_PATH` environment variable
- `./CrmSvcUtil.exe` and `./tools/CrmSvcUtil.exe`
- common Dynamics SDK install folders under Program Files
- NuGet global packages (`microsoft.crmsdk.coretools`)

## Security Notes

- Prefer certificate or secret providers for production credentials.
- Avoid committing real secrets in `dataverse.tools.json`.

## License

MIT

## Versioning

DataverseTools follows semantic versioning. See `CHANGELOG.md` for release notes.




