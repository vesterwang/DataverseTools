# AGENTS.md - DataverseTools Contributor Rules (Compact)

Mandatory rules for AI/coding agents in this repo. If any rule conflicts with a direct user request, ask for confirmation first.

## 1. Scope
Applies to:
- `DataverseTools.Core`
- `DataverseTools.Cli`
- `DataverseTools.Tests`
- `DataverseTools.Plugin.Sample`
- `DataverseTools.Plugin.Tests`
- `README.md`
- `docs/*`

## 2. Command Quality Rules (All Commands)
For built-in and plugin commands:
- Use PowerShell-style names: `Verb-Noun`.
- Implement `IToolCommand`.
- Validate required args and print a clear `Usage:` line on missing/invalid input.
- Return `0` on success, non-zero on failure.
- Keep output concise/actionable.
- No hidden side effects in read/list commands.

Built-in specifics (`DataverseTools.Core/Commands/*`):
- Use `context.GetRequiredActiveEnvironment()` for env-required actions.
- Use `context.ConfigurationStore.SaveAsync(...)` for persisted config writes.

Plugin specifics (`DataverseTools.Plugin.*`):
- Keep code in plugin projects, not `DataverseTools.Core/Commands`.
- Expose commands via `IToolModule` or type-based `IToolCommand` discovery.
- Use `Category = "Plugin"` only when explicitly required; otherwise keep namespace-derived behavior.
- Use `await context.GetOrCreateConnectionAsync(cancellationToken)` for Dataverse access.
- Keep plugin behavior isolated from built-in runtime/registration behavior.

## 3. Placement and Discovery
- Built-in commands: `DataverseTools.Core/Commands/<Category>/`.
- Preserve namespace patterns used for category resolution/discovery.
- Plugin commands: plugin project folders (for example `DataverseTools.Plugin.Sample/Commands/...`).
- Follow plugin discovery conventions in `docs/EXTENDING.md`.

## 4. Tests (Required for Behavior Changes)
Any behavior change requires tests. For command additions/changes, cover:
- success path
- validation path (missing/invalid input)
- at least one failure/error path

Locations:
- Core/runtime: `DataverseTools.Tests`
- Plugin behavior: `DataverseTools.Plugin.Tests`

## 5. Docs (Required for User-Facing Changes)
- User-facing command behavior changes: update `README.md` with usage + at least one example.
- Extensibility/plugin behavior changes: update `docs/EXTENDING.md`.
- If docs are not updated, state why in final response.

## 6. Verification Before Completion
Run:

```powershell
dotnet build DataverseTools.sln
dotnet test DataverseTools.sln
```

If build/tests fail or cannot run, report:
- what was run
- exact failure area
- impact on confidence

## 7. Change Discipline
- Avoid unrelated refactors.
- Do not edit generated outputs unless explicitly requested.
- Do not commit secrets/credentials.
- Prefer small, reviewable diffs.
- Preserve backward compatibility unless breaking changes are explicitly requested.

## 8. Final Response Requirements
For code changes, include:
- files changed
- behavior summary
- tests added/updated
- build/test results
- docs updated (or explicit reason not needed)

For code reviews, list findings first by severity with file references.

## 9. Preferred Workflow
1. Read related command/runtime/tests.
2. Implement minimal correct change.
3. Add/update tests.
4. Update docs.
5. Build and test solution.
6. Report with explicit file paths.

## 10. Reference Docs
- `.github/copilot-instructions.md`
- `docs/AI_COMMAND_WORKFLOW.md`
- `docs/EXTENDING.md`
- `agent.md`
