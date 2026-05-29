# /project:add-migration

Add a new EF Core migration for: **$ARGUMENTS**

## Steps

1. Make sure all `IEntityTypeConfiguration<T>` changes are saved and the project builds:
   ```bash
   dotnet build CleanArcStack.sln
   ```

2. Create the migration (run from repo root):
   ```bash
   dotnet ef migrations add $(date +%Y%m%d)_$ARGUMENTS \
     --project src/CleanArcStack.Infrastructure \
     --startup-project src/CleanArcStack.API
   ```

3. Review the generated migration file in `src/CleanArcStack.Infrastructure/Persistence/Migrations/`.
   - Verify `Up()` and `Down()` are correct and reversible.
   - Check for any unintended table/column renames.
   - Ensure strongly typed ID columns use the correct underlying type (usually `uuid`).

4. Build again to confirm no compilation errors:
   ```bash
   dotnet build CleanArcStack.sln
   ```

## Rules

- Migration name format: `YYYYMMDD_PascalCaseDescription` (e.g. `20260527_AddOrderTable`)
- Never use `EnsureCreated()` — always `MigrateAsync()` (already wired in `Program.cs`)
- The API runs `db.Database.MigrateAsync()` automatically on startup — no manual apply step needed in development
- On Docker: `docker compose up -d --build api` will apply pending migrations on container start

## Verify (optional)

To verify the migration will apply cleanly against the running database:
```bash
docker compose up -d
docker compose logs api --tail=50
```
Look for `Applied migration:` log entries.

