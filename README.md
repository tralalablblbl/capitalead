# Capitalead

A service that imports real-estate prospects scraped by [Lobstr](https://lobstr.io) into [noCRM](https://www.nocrm.io) prospecting lists. It keeps a copy in PostgreSQL to avoid uploading the same phone number twice and to calculate KPIs. It can also load prospects from Excel files into noCRM, or convert them to CSV.

Built with ASP.NET Core, Entity Framework Core and Hangfire.

## Requirements

- PostgreSQL
- Lobstr and noCRM API tokens
- Docker, or the .NET 11 SDK to run it without Docker

## Run with Docker

1. Fill in `.env` in the repository root (see [Configuration](#configuration)). The file is tracked by git, so do not commit real tokens.
2. Start the service:

   ```bash
   docker-compose up -d --build
   ```

The API is then available at `http://localhost:8055`. Docker Compose does not start PostgreSQL. If the database runs on your own machine, Docker Desktop reaches it with `Host=host.docker.internal`, not `localhost`.

## Run locally

1. Set the connection string and tokens in `Capitalead/Properties/launchSettings.json`, without committing real tokens.
2. Start the service:

   ```bash
   dotnet run --project Capitalead
   ```

The API is then available at `http://localhost:5299`, with Swagger at `http://localhost:5299/swagger`. Scheduled jobs are disabled in this profile.

**In both cases, pending database migrations are applied at startup.**

## Configuration

All settings are environment variables.

| Variable | Description |
| :- | :- |
| `ConnectionString__Default` | PostgreSQL connection string. Required. |
| `lobstr_auth_token` | Lobstr API token |
| `nocrm_auth_token` | noCRM API key |
| `nocrm_user_email` | noCRM user who owns the lists the service creates |
| `run_migration_cron` | Schedule of the main import. `.env` sets it to daily at 9:00 UTC. |
| `run_calculate_kpi` | Schedule of the KPI calculation. `.env` sets it to hourly, from 9:15 to 22:15 UTC. |
| `run_threads_count` | Number of clusters imported in parallel. Defaults to 1. |
| `files_store_folder` | Folder for Excel files downloaded from Google Drive |
| `db_files_store_folder` | Folder with Excel files to load into the database |
| `db_export_files_store_folder` | Folder for exported CSV files |

Schedules are cron expressions in UTC. Set one to `none` to disable that job. The three folder variables are not passed through `docker-compose.yaml`, so the Excel features currently work only in a local run.

## API

Every endpoint is a `GET` under `/api/v1`. All except `run-info` start a background job and return immediately, so check the logs for the result. The endpoints have no authentication: do not expose the service to the internet.

| Endpoint | What it does |
| :- | :- |
| `run` | Runs the main import from Lobstr to noCRM |
| `run-info` | Shows the progress of the main import |
| `calculate-kpi` | Updates list statistics, users and prospect statuses from noCRM |
| `find-duplicates` | Records prospects with duplicate phone numbers in the database |
| `import-sheets` | Adds existing noCRM lists to the database and links prospects to them |
| `migrate-sheets` | Copies prospects missing from the new lists out of old-format noCRM lists |
| `download-files` | Downloads Excel files from Google Drive |
| `export-file/{fileName}` | Loads a downloaded Excel file into noCRM lists |
| `create-db-files` | Registers the Excel files in `db_files_store_folder` |
| `export-db-files` | Loads registered Excel files into the database |
| `export-to-csv` | Exports the loaded prospects to CSV files, grouped by zipcode |

`Capitalead/Capitalead.http` has a sample request for each one.

### How the main import works

1. Creates a noCRM list for each active Lobstr cluster that does not have one.
2. Fetches completed runs that have not been processed yet.
3. Skips prospects without a phone number or whose number is already in the database.
4. Uploads the rest to the cluster's noCRM lists, creating a new list when the existing ones are full, and saves them to the database.

The list's tags hold the cluster ID, cluster name and list number. The service uses them to match lists to clusters, so do not edit them in noCRM.

### Converting Excel files to CSV

1. Put the files in `db_files_store_folder` and call `create-db-files`.
2. In the `DbFiles` table, fill in the column numbers for each file (`PhoneColumns`, `NameColumns` and so on, counting from 0) and set `ReadyForExport` to `true`.
3. Call `export-db-files`, then `export-to-csv` once it has finished.

## Development

```bash
dotnet build Capitalead.sln
```

To add a database migration, install the `dotnet-ef` tool and run this in the `Capitalead` folder:

```bash
export ConnectionString__Default='Host=localhost;Database=capitalead;Port=5432;User Id=postgres;Password=postgres'
dotnet ef migrations add {MigrationName}
```

The architecture and code conventions are described in [AGENTS.md](AGENTS.md).

API documentation: [Lobstr](https://lobstrio.docs.apiary.io/) (may need a VPN), [noCRM](https://www.nocrm.io/api/).

## License

Public domain, see [LICENSE](LICENSE).
