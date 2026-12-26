# Struct

Build your own PC, going through the step-by-step guide and recommendation algorithms!

## Welcome

It's great to see you here! This is a project I created for my final thesis as part of the “**Software and Database Development**” specialization within the Computer Science major.

## What Struct is

Struct is an engineering thesis project at PJATK. You give a budget and a purpose (Gaming or Work), and optionally games (Gaming), work tasks (Work) or parts you already chose. It returns a compatible PC build. Each part comes with its score, rank and share of the price; a slot that stays empty comes with the reason.

## How it works

```mermaid
flowchart LR
    R["Request: budget, purpose,<br/>games or tasks, own parts"] --> E["Recommendation engine:<br/>profile and candidates"]
    E --> S["Solver: multi-start over<br/>greedy + local search"]
    C["Compatibility rules"] --> S
    O["Part scores and objective"] --> S
    S --> B["Build: one part per slot"]
    S -. "games picked" .-> G["Exact solver, game weights;<br/>shown only if better"]
    G --> B
```

- [Compatibility](src/Struct.BLL/Core/Compatibility): CPU and cooler sockets, RAM type, slots and capacity, PSU wattage, GPU length, cooler height and class, board form factor.
- [Scores](src/Struct.BLL/Core/Scoring): CPU and GPU scores are PassMark ratios. RAM, SSD, board, case and cooler are scored from their specs. The PSU is not scored.
- [Solvers](src/Struct.BLL/Core/Recommendation): greedy (baseline), greedy + local search, multi-start (the live one, one run per platform) and an exact branch-and-bound (the reference).
- [Objective](src/Struct.BLL/Core/Recommendation/BuildObjective.cs): weighted sum of part scores, minus a CPU/GPU imbalance penalty for Gaming. Builds with more filled slots always rank higher.
- [Games](src/Struct.BLL/Core/Recommendation/Games) and [work tasks](src/Struct.BLL/Core/Recommendation/Tasks) add minimum requirements and move weight between slots. Weights and limits are in [appsettings.json](src/Struct.API/appsettings.json).

Endpoints: `POST /api/algorithms/recommend`, `/alternatives` (other parts for each slot of a build) and `/validate-build`. Swagger UI is at `/swagger` in Development.

An incomplete `recommend` answer carries `minBudget`, the budget of the cheapest complete build around the pinned parts, when money is the reason. In `/alternatives`, each part that does not fit lists the clashing slots (`conflicts`), and each part has the watts the build would then need (`requiredWatts`).

## Data

The repository has no real data:

- The component catalog is the author's own work.
- PassMark's terms do not allow publishing its benchmark tables.

[tests/fixtures](tests/fixtures) holds a small catalog, PassMark-like tables and a games table. All prices, marks and game requirements in them are invented. They are enough to run everything, but results from them mean nothing.

The API reads these files, from `data/` by default (gitignored):

| File | When | How to get it |
|---|---|---|
| `clean_database.json` | to fill an empty database | `python3 scraper/excel_to_catalog.py --snapshot-date YYYY-MM-DD` converts your `data/catalog.xlsx` |
| `benchmarks/CPU_benchmark_v4.csv`, `benchmarks/GPU_benchmarks_v7.csv` | every start | with the right to use PassMark data: `cd scraper && python3 fetch_benchmarks.py` |
| `benchmarks/games.csv` | every start | written by hand, columns as in [the fixture](tests/fixtures/benchmarks/games.csv). Each CPU and GPU it names must be in the PassMark tables |

The PassMark tables must also contain the reference parts named in [BenchmarkScores.cs](src/Struct.BLL/Core/Scoring/Benchmarks/BenchmarkScores.cs). The Python packages are in [requirements.txt](scraper/requirements.txt).

## Run it

Requirements: .NET SDK 9.0, Node 24, Docker with Compose v2. For `scripts/smoke.sh`: bash, curl, jq. For the scraper tools: Python 3.13.

### With Docker

From the repository root, with the invented fixtures:

```bash
cat > .env <<'EOT'
POSTGRES_DB=struct_db
POSTGRES_USER=postgres
POSTGRES_PASSWORD=postgres
STRUCT_CATALOG_DIR=./tests/fixtures
EOT
docker compose up --build -d
scripts/smoke.sh
```

The API is at http://localhost:8080, PostgreSQL at port 5322. With your own data, remove the `STRUCT_CATALOG_DIR` line (the default is `./data`).

### Frontend

```bash
cd frontend
npm ci --ignore-scripts
npm run dev
```

Vite prints the address, by default http://localhost:5173. The frontend calls the API at `http://localhost:8080`; set `VITE_API_BASE` for another one. The API accepts browser requests from the local machine only.

### API without Docker

You need PostgreSQL 15. `docker compose up -d db` starts one on port 5322 (it needs the `.env` above); for your own server, change the port and password below.

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" \
  "Host=localhost;Port=5322;Database=struct_db;Username=postgres;Password=postgres" --project src/Struct.API

Seeding__CatalogPath=../../tests/fixtures/clean_database.json \
Seeding__BenchmarksPath=../../tests/fixtures/benchmarks \
dotnet run --project src/Struct.API
```

The API is at http://localhost:5165. With your own data in `data/`, omit the two `Seeding__` lines. On an empty database, EF Core first logs one `fail:` line about `__EFMigrationsHistory`; this is expected. To use the frontend, start it with `VITE_API_BASE=http://localhost:5165 npm run dev`.

### Loading another catalog

The API seeds only an empty database, so it never deletes parts that saved builds use. To load another catalog, start from an empty database: `docker compose down -v` (this also deletes saved builds), or give another `Database=` name in the connection string.

## Tests

| What | Command |
|---|---|
| Backend | `dotnet test Struct.sln` |
| Frontend | `cd frontend && npm run lint && npm run build && npm test` |
| End to end (API on port 8080) | `cd frontend && npm run test:e2e:install && npm run test:e2e` |
| Scraper | `cd scraper && pip install --only-binary=:all: --require-hashes -r requirements.txt && pytest` (use a virtual environment) |

## Evaluation harness

The [harness](tools/Struct.Evaluation) compares the solvers and checks that the builds are plausible. It needs no database and no API. Run it from the repository root.

Fresh clone, invented fixtures (under a minute):

```bash
# Only in a clone without real tables: this overwrites data/benchmarks/.
mkdir -p data/benchmarks
cp tests/fixtures/benchmarks/CPU_benchmark_v4.csv tests/fixtures/benchmarks/GPU_benchmarks_v7.csv data/benchmarks/
dotnet run -c Release --project tools/Struct.Evaluation tests/fixtures/clean_database.json
```

Real data (about 20 minutes on an Apple M-series laptop):

```bash
dotnet run -c Release --project tools/Struct.Evaluation
```

It reads the catalog (first argument, default `data/clean_database.json`), the two PassMark tables (always `data/benchmarks/`) and `src/Struct.API/appsettings.json`. It does not read `games.csv`. Each run writes a new folder `data/eval/runs/<local time>/`; a second argument sets another folder, which must be empty and inside `data/`.

| File | What it shows |
|---|---|
| `grid.csv` | All four solvers for both purposes, budgets 3000 to 25000 zł in steps of 125. One row per budget, purpose and solver |
| `topk.csv` | The exact solver with only the 10, 20, 40 or all best parts per slot, at a few budgets: what the shortlist loses |
| `lambda.csv` | The solvers with different weights of the CPU/GPU imbalance penalty, at a few budgets |
| `tasks.csv` | Like `grid.csv` for each work task: at its minimum budget, then at every multiple of 500 zł up to 25000. `work` rows are plain Work for comparison |
| `sanity.csv` | Plausibility findings for `multistart` and `exact`: `violation`, `exempt` (the limit is broken, but nothing better was available: no power supply in range, or no single-slot upgrade fits the money left) or `report` (information). Rules are in [Plausibility.cs](tools/Struct.Evaluation/Plausibility.cs) |
| `run.json` | Commit, dirty flag, arguments, catalog row count, hashes of catalog and tables, duration |
| `clean_database.json`, `appsettings.json`, two PassMark CSVs | Copies of the inputs |
| `changes.patch` | Uncommitted changes, only when the working tree was dirty |
| `data/eval/history.csv` | Outside the run folder: one line per finished run, with mean and worst `pct_of_optimal` of `multistart` and its violations |

Columns of `grid.csv`, `topk.csv`, `lambda.csv` and `tasks.csv`:

| Column | Meaning |
|---|---|
| `topk` | Exact solver only (empty for the others): how many best parts per slot it may use, `all` means no limit. The power supply slot also keeps the cheapest unit of each wattage |
| `lambda` | Weight of the CPU/GPU imbalance penalty used in the row |
| `price`, `budget_used_pct` | Total price of the build in zł, and that total as a percentage of the budget |
| `cpu_score`, `gpu_score` | Raw scores for the row's purpose, empty if the build has no such part. The website shows their square root (`PerformanceScorer.Display`), so the two do not look alike |
| `objective` | The value the solvers maximize (higher is better). Compare only builds that fill the same slots |
| `pct_of_optimal` | `objective` as a percentage of the best build among the compared runs (most filled slots, then highest objective). Empty if the run filled other slots or the best value is not positive |
| `filled` | Number of parts in the build |
| `complete` | `true` if no slot is left empty |
| `timed_out` | The exact solver reached its time limit (`Engine:ExactSolver` in `appsettings.json`) |
| `ref_proven` | `true` if the exact solver over all parts finished in time, so the reference is the true optimum. If `false`, it is only the best build found |
| `ms` | Solve time: median of 5 runs for the heuristics, one run for exact |

The run folder and `sanity.csv` contain private catalog data when you use the real catalog. Keep them under `data/`.

## Architecture

Three layers, referenced in one direction: [API](src/Struct.API) → [BLL](src/Struct.BLL) → [DAL](src/Struct.DAL) (EF Core, PostgreSQL). The [frontend](frontend) is React and Vite. More detail for contributors is in [CLAUDE.md](CLAUDE.md).

Struct DB Schema v2.0 (since this drawing, `Component` gained `Price` and `SourceUrl`, and `Profile.SecondName` is now `LastName`):

<img width="3040" height="1286" alt="Struct database schema" src="https://github.com/user-attachments/assets/ae0f69b2-4585-4b3e-99f5-eb16b5247e0b" />

## Known limits

The release criteria and their state are in [docs/v1.0.md](docs/v1.0.md).

- No sign-in. Account, saved-build and other CRUD endpoints are open, and the stored password is a placeholder.
- One build per request. For other parts, ask `/api/algorithms/alternatives`.
- Prices are a snapshot from one shop (x-kom.pl). They are not updated live.
- A missing spec usually skips the compatibility check that needs it. The power check assumes a default TDP instead.
- Work task requirements come only from vendor requirement pages (`Sources` in `appsettings.json`), not from measurements.
