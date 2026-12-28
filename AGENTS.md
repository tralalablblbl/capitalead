# AGENTS.md

This file provides guidance to AI coding agents working with code in this repository.

## What this is

A single ASP.NET Core minimal-API project (`Capitalead/`) that syncs real-estate prospects scraped by Lobstr (api.lobstr.io) into noCRM prospecting lists, keeping a PostgreSQL copy for deduplication and KPIs. It also has two separate pipelines that process Excel files. There is no test project and no lint configuration.

## Commands

Run from the repository root unless noted.

```bash
dotnet build Capitalead.sln
dotnet run --project Capitalead          # "http" launch profile, http://localhost:5299, Swagger at /swagger
docker-compose up -d                     # reads .env, exposes port 8055
```

EF Core migrations, run from `Capitalead/`. The environment variable is required even to create a migration:

```bash
export ConnectionString__Default='Host=localhost;Database=capitalead;Port=5432;User Id=postgres;Password=postgres'
dotnet ef migrations add {MigrationName}
dotnet ef migrations list --no-connect   # works without a database
```

- The app applies pending migrations at startup (`Program.cs`), so running it against a database changes that database's schema.
- `Capitalead/Capitalead.http` has a sample request for every endpoint.
- The image tags in `Capitalead/Dockerfile` must match `TargetFramework` in the csproj; update them together.

## Configuration

Settings are flat environment variables, set in `launchSettings.json` locally and in `.env` for Docker. `docker-compose.yaml` lists each variable explicitly, so a new one must be added there too.

- `ConnectionString__Default` is read with `Environment.GetEnvironmentVariable`, not `IConfiguration`, so putting it in appsettings or user secrets has no effect.
- `lobstr_auth_token`, `nocrm_auth_token`, `nocrm_user_email` (owner of created CRM lists)
- `run_migration_cron`, `run_calculate_kpi`: Hangfire cron expressions; empty or `none` disables the job. The launch profile disables both.
- `run_threads_count`: number of clusters processed in parallel (default 1)
- `files_store_folder`, `db_files_store_folder`, `db_export_files_store_folder`: used by the Excel pipelines. They are not passed through docker-compose, so those pipelines only work locally as configured.

## Architecture

**Endpoints only enqueue work.** Every `/api/v1/*` route is a GET that enqueues a Hangfire job and returns 200 immediately, except `run-info`, which reports import progress. Outcomes and errors are visible only in the logs (and in the `Imports` table for the main import). `Scheduler` registers the recurring jobs. Hangfire uses in-memory storage and progress lives in `IMemoryCache` (`runInfo`), so both are lost on restart. Jobs rethrow exceptions to trigger Hangfire's automatic retries.

"Migration" in service and endpoint names (`StartMigration`, `RunMigration`, `run_migration_cron`) means the Lobstr to noCRM import, not EF migrations.

### Main import (`/run`)

`MainService.StartMigration` → `CrmDataProcessingService.RunMigration` per cluster → `LobstrService` / `NoCrmService`.

1. Create a noCRM list for each active Lobstr cluster that has none.
2. Process clusters in parallel, each in its own DI scope because `AppDatabase` is not thread-safe.
3. For each cluster, fetch finished runs not yet in `ProcessedRuns`, drop records whose phone already exists in `Prospects`, upload the rest to noCRM, then save them to the database.

Runs are written to `ProcessedRuns` before the CRM upload, and several `LobstrService` read methods and `NoCrmService.UploadData` log exceptions and continue. A failed fetch or upload can therefore leave a run marked as processed and never retried.

### Conventions shared across services

- **noCRM list tags link lists to clusters**: `[clusterId, clusterName (max 50 chars), index]`. A list counts as managed only if it has at least 3 tags and the first is 32 characters long. Lists with exactly 2 tags are the old format, handled by `migrate-sheets`. Titles look like `V3 - {clusterName} {index:000}`.
- **Row content is positional**: Neighborhood, Parsing Date (`dd/MM/yyyy`), Type, Téléphone, Rooms, Size, Energy. The order is defined in `Helper.TransformJSON` and `BuildJsonBodyForCreatingProspList` and read by index throughout `CrmDataProcessingService` (phone is index 3).
- **Lists are capped at 4999 data rows**; uploads to existing lists go in chunks of 100.
- **Phone is the deduplication key** and has a unique index. `CalculateKpi` stores real CRM duplicates as `{phone}_{prospectId}`, so `Prospect.Phone` is not always a plain number.
- **`AppDatabase` is configured with `NoTracking`**: changes to queried entities are not saved unless you call `Update(...)` or use `ExecuteUpdateAsync`.

`calculate-kpi` syncs in the other direction: it reads every known list from noCRM and updates `Spreadsheets` counters, `Users`, and each prospect's `ProspectId`, `LeadId` and `Disabled`.

### Excel pipelines

These are independent of each other and of the main import, with separate tables:

- **`FilesExporter`** (Google Drive → noCRM): `download-files` fetches files and records them in `FilesForExport`; `export-file/{fileName}` turns each worksheet into noCRM lists. The `nocrm_user_email` user must already exist in `Users`, which `calculate-kpi` populates.
- **`DbFilesExporter`** (local folder → database → CSV): `create-db-files` registers files in `DbFiles`. Then, directly in the database, someone must fill in the zero-based `*Columns` index lists for each file and set `ReadyForExport`. `export-db-files` loads the rows into `DbProspects`, and `export-to-csv` writes CSVs grouped by the first two characters of the zipcode. Only columns A to Z are supported.

Both stream worksheets with `OpenXmlReader` and resume after a failure from saved progress (`SheetFromFile.ProcessedCount`, or the highest `DbProspect.RowNumber`), so keep row counting consistent when changing the parsing loops.

## API docs

- Lobstr: https://lobstrio.docs.apiary.io/ (README notes a VPN is needed)
- noCRM: https://www.nocrm.io/api/
