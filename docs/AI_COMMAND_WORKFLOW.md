# AI Command Workflow

Use this workflow when asking AI to create a new DataverseTools command.

## Reusable prompt

```text
Create a new built-in command for DataverseTools.

Command name: <Verb-Noun>
Goal: <what the command should do>
Arguments:
- <Arg1> (required|optional): <description>
- <Arg2> (required|optional): <description>

Requirements:
- Add command class in the correct subfolder (`Core`, `Environment`, `EarlyBound`) for auto-discovery by BuiltInModule
- Validate required args and print Usage line on missing args
- Return 0 success / non-zero failure
- Add/update unit tests in DataverseTools.Tests (success + validation + failure)
- Update README with one usage example
- Run dotnet build and dotnet test
```

## AI acceptance checklist

- [ ] Command appears in `List-Command`
- [ ] Usage line exists for invalid/missing args
- [ ] Environment-sensitive behavior is explicit
- [ ] Tests added and passing
- [ ] README updated

## HTML template workflow

Use this when adding or updating browser-based command UIs.

- Keep all HTML templates under `DataverseTools.Core/Commands/Templates`.
- Reuse shared assets by referencing relative files in templates: `<link rel="stylesheet" href="./SharedStyles.css" />` and `<script src="./SharedScripts.js"></script>`.
- Keep command-specific logic in external files (`<TemplateName>.js`) and keep template-specific styles in external files (`<TemplateName>.css`) when needed.
- Keep only small runtime config bootstraps inline in HTML (for token replacement values such as environment URL, default page size, or serialized payload data).
- Reuse shared JS components for repeated behaviors (for example `TemplateUiRuntime.js` and `QueryCollapse.js`) before adding template-local duplicates.
- Load templates via `HtmlTemplateRenderer.Render("<TemplateName>.html")` instead of reading embedded resources directly from each command.
- Serve static template assets via `HtmlTemplateRenderer.TryGetTemplateAsset(...)` to avoid per-command route duplication.

## Example prompt

```text
Create a new built-in command `Get-Solution` to retrieve a Dataverse solution by unique name.
Arguments:
- UniqueName (required)
- Select (optional)

Requirements:
- Ensure namespace/subfolder places command in the intended category for BuiltInModule auto-discovery
- Usage: Get-Solution -UniqueName <name> [-Select <field>]
- Add tests for success, missing UniqueName, not found
- Update README command examples
- Build and test the solution
```

## Example prompt (plugin project)

```text
Create a new command in a plugin project instead of BuiltInModule.

Plugin project: DataverseTools.Plugin.MyTools
Module class: MyToolsModule
Command name: Get-PluginHealth
Goal: print plugin health and active environment name

Requirements:
- Command must implement IToolCommand and be returned by IToolModule.GetCommands()
- Use Category = "Plugin"
- Return 1 when no active environment, 0 otherwise
- Add/adjust tests in DataverseTools.Tests
- Update docs/EXTENDING.md with usage
- Build and run dotnet test
```
