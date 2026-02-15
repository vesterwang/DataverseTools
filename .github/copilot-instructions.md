# DataverseTools AI Contribution Instructions

This repository is designed so AI can add new commands safely and consistently.

## Command architecture

- Built-in commands live in `DataverseTools.Core/Commands/BuiltInModule.cs`.
- Commands implement `IToolCommand` and are discovered by `BuiltInModule.GetCommands()`.
- Command names must follow PowerShell style: `Verb-Noun`.
- Parse behavior is handled by `CommandRuntime` (`-Param value` tokens).

## Required implementation rules for new commands

1. Add the command class in the appropriate subfolder (`Core`, `Environment`, `EarlyBound`); it is auto-discovered by `BuiltInModule.GetCommands()`.
2. Include `Name` and `Description`.
3. Validate required arguments and print a `Usage:` line when missing.
4. For environment-sensitive commands, rely on runtime banner and call `context.GetRequiredActiveEnvironment()`.
5. Persist settings only through `context.ConfigurationStore.SaveAsync(...)`.
6. Return `0` on success and non-zero on failure.
7. Keep command output concise and actionable.

## Required tests for new commands

- Add or update tests under `DataverseTools.Tests`.
- Cover at minimum:
  - success path
  - missing required argument path
  - one failure/error path
- Run: `dotnet test DataverseTools.sln`.

## Docs update required

- Add command usage to `README.md` (including one concrete example).
- If command is extensibility-related, update `docs/EXTENDING.md`.

## Prompt pattern for AI

When asked to add a command, AI should:

1. Read current `BuiltInModule.cs` and related tests.
2. Implement command + registration.
3. Add/adjust tests in `DataverseTools.Tests`.
4. Update docs.
5. Build and run tests.
