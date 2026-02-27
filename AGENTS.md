# AI Contributor Rules

Mandatory rules for AI agents working in this repository.

## Command Implementation

**All commands must:**
- Use PowerShell-style names: `Verb-Noun`
- Implement `IToolCommand`
- Validate args and print `Usage:` line if missing/invalid
- Return `0` on success, non-zero on failure
- Keep output concise

**Built-in commands** (`DataverseTools.Core/Commands/<Category>/`):
- Use `context.GetRequiredActiveEnvironment()` for env-required actions
- Use `context.ConfigurationStore.SaveAsync(...)` for config persistence
- Auto-discovered by namespace/folder pattern

**Plugin commands** (`DataverseTools.Plugin.*/Commands/`):
- Expose via `IToolModule.GetCommands()` or type discovery
- Use `await context.GetOrCreateConnectionAsync(cancellationToken)` for Dataverse access
- Keep isolated from built-in runtime
- **Never modify files in `DataverseTools.Core/` folder**

## Testing (Required)

For any command change, add tests covering:
- Success path
- Validation/missing args
- Failure scenario

Location: `DataverseTools.Tests` or `DataverseTools.Plugin.Tests`

## Documentation (Required)

- Command behavior -> update `README.md` with usage example
- Plugin/extensibility -> update `docs/EXTENDING.md`

## Verification Workflow

1. Read existing code/tests
2. Implement minimal change
3. Add/update tests
4. Update docs
5. Run:
   ```powershell
   dotnet build DataverseTools.sln
   dotnet test DataverseTools.sln
   ```
6. Report: files changed, test results, docs updated

## Final Response

Include:
- Files changed with paths
- What changed
- Test results
- Doc updates (or why not needed)

## Collaboration Guardrails

- Flag requirements that are unclear, too large, or token-heavy.
- Before major changes, check for uncommitted work, ask how to proceed, and remind the user to commit/push.
- For major changes, sanity-check scope and share a concise design plan before implementation.

## UI Command Consistency

- For new UI commands, reuse the existing command, template, and design patterns.

## References

- `docs/AI_COMMAND_WORKFLOW.md` - prompt templates for users
- `docs/EXTENDING.md` - extensibility guide
