---
mode: agent
tools:
  - terminal
  - problems
  - codebase
description: "Add a new EF Core migration"
---

Add a new EF Core migration for: **${input:migrationDescription}**

## Steps

1. Verify the project builds cleanly:
   ```bash
   dotnet build CleanArcStack.sln
   ```
   Fix any errors before continuing.

2. Create the migration (run from repo root):
   ```bash
   dotnet ef migrations add $(date +%Y%m%d)_${input:migrationDescription} \
     --project src/CleanArcStack.Infrastructure \
     --startup-project src/CleanArcStack.API
   ```

3. Review the generated file in `src/CleanArcStack.Infrastructure/Persistence/Migrations/`:
   - Verify `Up()` and `Down()` are correct and reversible
   - Strongly typed ID columns should use `uuid` type
   - Check for unintended table/column renames

4. Build again to confirm the generated migration compiles:
   ```bash
   dotnet build CleanArcStack.sln
   ```

## Rules

- Migration name format: `YYYYMMDD_PascalCaseDescription`
- Never `EnsureCreated()` — always `MigrateAsync()` (already wired in `Program.cs`)
- The API applies pending migrations automatically on startup — no manual step needed

