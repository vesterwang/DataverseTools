# AGENTS.md - Strict Contributor Rules for DataverseTools

This document defines mandatory rules for AI/coding agents working in this repository.
If a rule conflicts with a direct user request, ask for confirmation before proceeding.

## 1. Scope
These rules apply to all changes across:
- `DataverseTools.Core`
- `DataverseTools.Cli`
- `DataverseTools.Tests`
- `DataverseTools.Plugin.Sample`
- `DataverseTools.Plugin.Tests`
- `README.md`
- `docs/*`

## 2. Non-Negotiable Built-In Command Rules
For built-in command changes in `DataverseTools.Core/Commands/*`:
- MUST use PowerShell-style command names: `Verb-Noun`.
- MUST implement `IToolCommand`.
- MUST validate required arguments.
- MUST print a clear `Usage:` line for missing/invalid required arguments.
- MUST return `0` for success and non-zero for failure.
- MUST keep output concise and actionable.
- MUST use `context.GetRequiredActiveEnvironment()` for environment-required actions.
- MUST use `context.ConfigurationStore.SaveAsync(...)` for persisted configuration writes.
- MUST NOT introduce hidden side effects in read/list commands.

## 3. Non-Negotiable Plugin Command Rules
For plugin command changes in `DataverseTools.Plugin.*` projects:
- MUST follow the same command quality rules as built-in commands (naming, validation, usage clarity, success/failure return codes, concise output).
- MUST place plugin command code in a plugin project, not under `DataverseTools.Core/Commands`.
- MUST implement `IToolCommand` for each command.
- MUST expose commands through one supported discovery pattern:
  - `IToolModule` implementation that returns command instances.
  - type-based `IToolCommand` discovery when no module type exists.
- MUST use `Category = "Plugin"` only when explicitly required by the task; otherwise preserve the repository's namespace-derived category behavior.
- MUST use `await context.GetOrCreateConnectionAsync(cancellationToken)` for Dataverse access.
- MUST keep plugin behavior isolated (no unintended changes to built-in command registration/runtime behavior).

## 4. Placement and Discovery Rules
- MUST place built-in commands in the correct `DataverseTools.Core/Commands/<Category>/` folder.
- MUST preserve namespace patterns used for category resolution.
- MUST ensure command remains discoverable through built-in module/runtime discovery behavior.
- MUST place plugin commands under their plugin project folders (for example `DataverseTools.Plugin.Sample/Commands/...`).
- MUST ensure plugin commands are discoverable by plugin loading conventions documented in `docs/EXTENDING.md`.

## 5. Testing Rules (Mandatory)
Any behavior change requires tests.

For command additions or command behavior changes, MUST add/update tests that cover:
- success path
- validation path (missing/invalid input)
- at least one failure/error path

Test locations:
- core/runtime behavior: `DataverseTools.Tests`
- plugin-specific behavior: `DataverseTools.Plugin.Tests`

## 6. Documentation Rules (Mandatory)
For user-facing command behavior changes:
- MUST update `README.md` with usage and at least one concrete example.

For extensibility/plugin behavior changes:
- MUST update `docs/EXTENDING.md`.

If no docs update is needed, the final response MUST explicitly state why.

## 7. Verification Rules Before Completion
Before claiming work complete, MUST run:

```powershell
dotnet build DataverseTools.sln
dotnet test DataverseTools.sln
```

If commands cannot run or fail, MUST report:
- what was run
- exact failure area
- impact on confidence

## 8. Safety and Change Discipline
- MUST avoid unrelated refactors in task-scoped changes.
- MUST NOT edit generated outputs unless user explicitly asks.
- MUST NOT commit secrets or credentials.
- MUST prefer small, reviewable diffs.
- MUST preserve backward compatibility unless change request explicitly allows breaking behavior.

## 9. Output and Review Discipline
Final response for code changes MUST include:
- files changed
- behavior summary
- tests added/updated
- build/test results
- docs updated (or explicit reason not needed)

For code review requests, findings MUST be listed first by severity with file references.

## 10. Preferred Workflow
1. Read related command/runtime/tests before editing.
2. Implement minimal correct change.
3. Add/update tests.
4. Update docs.
5. Build/test the solution.
6. Report results with explicit file paths.

## 11. Reference Docs
Use these as authoritative guidance:
- `.github/copilot-instructions.md`
- `docs/AI_COMMAND_WORKFLOW.md`
- `docs/EXTENDING.md`
- `agent.md`
