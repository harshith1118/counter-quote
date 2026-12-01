# Working in this project

A .NET API with a SQLite database, and a React + TypeScript frontend. The task is in `README.md`.

## Where things are

```
backend/CounterQuote.Api/
  Models/        what is stored; one class per table
  Data/          AppDbContext: one DbSet per table
  Migrations/    generated database changes; don't edit by hand
  Controllers/   the API; returns response DTOs
  Pricing/       design validation, geometry, quote fingerprinting and demo rate-card calculation
  Program.cs     startup; applies migrations, adds two sample jobs
backend/CounterQuote.Api.Tests/   xUnit tests on an in-memory SQLite database
frontend/src/
  api.ts         types and calls to the API
  pages/         one file per screen
  main.tsx       routes
data/app.db      the database, created on first run
```

The web app runs on port 5173 and the API on 5080. Vite sends `/api` to the API. Try API calls at http://localhost:5080/swagger.

## Commands

| Task | Where | Command |
|---|---|---|
| Run the API | `backend/CounterQuote.Api` | `dotnet run` |
| Run the web app | `frontend` | `npm install`, then `npm run dev` |
| Run the tests | `backend` | `dotnet test` |
| Check the frontend | `frontend` | `npm run build` |
| Change the database | `backend/CounterQuote.Api` | `dotnet tool restore`, then `dotnet ef migrations add <Name>` |

Docker configuration is present in `docker-compose.yml`, `backend/Dockerfile` and `frontend/Dockerfile`, but it was not runtime-verified in the environment used to prepare this submission. The native commands above are the verified path. If Docker is available and you choose to use it, review the Docker files first; changes in `frontend/src` are mounted into the container.

## Changing what gets saved

The database is SQLite, in `data/app.db`. To add a field:

1. Add the property to the class in `Models/`. A required field needs a default value, so existing rows stay valid.
2. Create a migration.
   - Without Docker: stop the API (Windows locks its files while it runs), then from `backend/CounterQuote.Api` run `dotnet tool restore` and `dotnet ef migrations add <Name>`.
   - With Docker: from the project folder run `docker compose run --rm api dotnet ef migrations add <Name>`. No need to stop it.
3. Add the field to the type in `frontend/src/api.ts`, then use it in the screen.
4. Run the tests. They fail if a model change has no migration.
5. Start the API again (`docker compose restart api` with Docker). It applies the migration and keeps saved data.

For a new table: add a class in `Models/`, add a `DbSet` in `Data/AppDbContext.cs`, then do the same. Related tables need explicit handling in `JobsController`:

- Reading: use a query with `.Include(...)` where related rows are needed.
- Updating: add, change and remove related rows yourself instead of relying on automatic list replacement.
- In the related class, keep `JobId` and leave out a `Job` property, which would make the JSON loop.

## Saving and quote behavior

The frontend saves a design with a supported payload containing `customerName`, `material` and `design`; it does not send prices, rates, quote lines or totals.

`PUT /api/jobs/{id}` does **not** require every field:

- `customerName` and `material` are the editable job fields sent by the frontend. `id` and `createdDate` in the payload are accepted for compatibility but ignored.
- If `design` is supplied as a JSON object, the backend validates and canonicalizes it, saves it, and generates the quote from the validated design.
- If `design` is omitted or explicitly `null`, the existing stored design and quote are preserved. A material change (or an explicit rate-card change) can regenerate the quote from the stored design when appropriate.
- An explicitly requested rate-card ID/version must be valid; invalid explicit requests are rejected instead of silently falling back.
- `GET /api/jobs/{id}` and `GET /api/jobs` return stored quote data and validation status. They do not silently recalculate or overwrite the stored quote.

Quote generation is backend-owned. The demo rate card lives in `backend/CounterQuote.Api/Pricing/RateCardRegistry.cs`; quote snapshots are produced by `QuoteSnapshotFactory.cs`; fingerprint/stale detection is handled by `QuoteFingerprintService.cs`.

Never change the database structure by hand; always use a migration.

To look at the data, open `data/app.db` in DB Browser for SQLite (https://sqlitebrowser.org). To start over, stop the app and delete every file in `data` that starts with `app.db`.
