# StoneApp Countertop Quoting (CounterQuote)

CounterQuote is a small countertop quoting tool for a shop workflow. It lets a user create a customer job, configure a countertop design (rectangle, L-shape, or U-shape), select material and fabrication options, save the design, and view a backend-generated **demo estimate**.

## Implemented Features

- **Jobs**: create and open customer jobs; saved jobs persist in SQLite.
- **Supported shapes**: rectangle, L-shape, and U-shape (canonical edge/corner IDs follow backend geometry order).
- **Design/geometry capabilities**:
  - Inch-based dimensions with validation.
  - Live SVG preview with dimensions, edge/corner labels, and role coloring.
  - Backend-owned geometry calculation (area, perimeter, edge lengths, corner classifications).
- **Selections affecting price**:
  - Material: Granite, Quartz, or Marble.
  - Edge roles/profiles: wall/none/finish/unclassified; finish edges can be eased or bullnose.
  - Corner roles/treatments: wall/none/finish/unclassified; finish corners can be square or rounded.
  - Sink cutouts: count (fabrication cutouts only).
- **Backend-generated demo quotation**:
  - Backend calculates pricing from a demo rate card and validated design.
  - Quote breakdown includes material, fabrication/installation, edge profiling, corner treatment, sink cutouts, total, currency, rate-card ID/version, pricing basis, demo status, and GST exclusion.
  - Quote states include draft, incomplete, stale quote, and complete.
  - Saved quotes are returned from stored data; GET does not silently recalculate.
- **Persistence**: SQLite database created on first run; migrations applied at startup.

## Technology Stack

- **Frontend**: React 18, TypeScript, Vite, TanStack React Query, React Router.
- **Backend**: ASP.NET Core (.NET 8), Entity Framework Core, SQLite.
- **Tests**: xUnit backend tests (in-memory SQLite).

## Prerequisites

- **.NET SDK 8.0 or newer** (project targets `net8.0`; `RollForward=Major`).
- **Node.js 18.x, 20.x, or 22+** (Vite 6 requirement; npm included). Node 20 LTS is recommended.
- Optional: **Docker Desktop** / Docker Compose for containerized run.

## Local Setup (without Docker)

Run backend and frontend in two terminals, both from the project folder (`counter-quote`).

### 1) Backend API

```powershell
cd backend/CounterQuote.Api
dotnet run
```

- API listens on **http://localhost:5080** by default (see `launchSettings.json`).
- Swagger UI: **http://localhost:5080/swagger**.

### 2) Frontend web app

```powershell
cd frontend
npm install
npm run dev
```

- Frontend runs on **http://localhost:5173**.
- Vite proxies `/api` to `http://localhost:5080` by default.

Open **http://localhost:5173** in a browser.

> Use either Docker or local .NET/Node setup at a time, not both on the same ports.

## Docker Setup

The repository includes `docker-compose.yml`, `backend/Dockerfile` and `frontend/Dockerfile`. Docker was **not available in the environment used to prepare this submission**, so the Docker setup was **not runtime-verified**. The verified setup is the native .NET SDK/Node.js path above. Review the Docker files before using them in a fresh environment.

## Tests and Build

### Backend tests

From `backend`:

```powershell
dotnet test CounterQuote.sln
```

### Frontend build

From `frontend`:

```powershell
npm run build
```

## Important Limitations

- **Demo pricing only**: the pricing catalogue is **illustrative Bengaluru demo pricing**, not supplier-approved pricing. Rates are backend-owned demo assumptions for evaluation and must be confirmed with actual suppliers before issuing a customer quotation.
- **GST excluded**: GST is not configured and is not applied to demo estimates.
- **Supported shapes only**: rectangle, L-shape, and U-shape. No freeform drawing, angled/non-90° legs, bumpouts, or shapes with more than three legs.
- **No auth/production deployment**: no authentication, authorization, payment workflow, supplier integration, or production hardening.
- **Quote validity**: incomplete/unclassified selections or stale saved quotes are not final quotations. The UI displays backend-returned quote data; it does not calculate prices locally.