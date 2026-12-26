# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Struct is a PJATK engineering-thesis project: an ASP.NET Core (.NET 9) Web API with a React frontend that recommends complete, compatible PC builds for a budget and purpose. The **recommendation engine is the agreed core feature**: algorithm quality and its defensibility matter more than breadth of features.

`README.md` has the overview, setup with the fixtures, the harness output and the known limits. `docs/v1.0.md` has the release criteria. Open tasks are in `~/Desktop/main/Claude/Claude+Obsidian/Struct/Backlog.md`.

## Private data

- **`data/` is gitignored on purpose: the repo is public and the dataset is the author's own work. Never commit it or anything generated from it.**
- PassMark's terms do not allow publishing its tables without permission. The CPU and GPU tables (`data/benchmarks/`) and the Disk Mark values in the catalog are local only. No real mark goes into code, tests, fixtures, config or commit messages.
- Everything in `tests/fixtures/` is invented: catalog prices, marks and the game requirements in `games.csv`. CI runs on it.

## Commands

```bash
# repo root
dotnet build Struct.sln
dotnet test tests/Struct.Tests/Struct.Tests.csproj
dotnet test --filter "FullyQualifiedName~RecommendationEngineTests"   # one class
dotnet test --filter "FullyQualifiedName~UpgradePass_SpendsLeftoverBudget_ToUpgradeTheGpu"   # one test (xUnit has no Name= filter)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=struct_db;Username=postgres;Password=<pw>" --project src/Struct.API
dotnet run --project src/Struct.API        # http://localhost:5165, Swagger at /swagger
docker compose up --build                  # API on :8080 and Postgres; needs .env (see README)
scripts/smoke.sh [http://localhost:8080]   # against a running API
dotnet run -c Release --project tools/Struct.Evaluation [path/to/clean_database.json] [output/dir]
dotnet ef migrations add <Name> --project src/Struct.DAL --startup-project src/Struct.API
dotnet ef database update       --project src/Struct.DAL --startup-project src/Struct.API

# frontend/
npm run lint && npm test && npm run build
npm run test:e2e                           # Playwright; the API must be up on :8080

# scraper/ (Python 3.13 venv; requirements.txt is uv-locked with hashes from requirements.in)
python excel_to_catalog.py --snapshot-date YYYY-MM-DD   # data/catalog.xlsx -> data/clean_database.json
python fetch_benchmarks.py                              # -> data/benchmarks/
pytest
```

- `appsettings.json` points at Postgres port 5432, but `compose.yaml` publishes the DB on host port **5322**. Override the port to run the API on the host against that DB.
- Tests bind the shipped `src/Struct.API/appsettings.json` (`TestConfig`).
- `[LocalCatalogFact]` tests are skipped without the real catalog and tables in `data/` (CI, a fresh worktree).
- The harness always reads `data/benchmarks/`. Its output folder must be empty and inside `data/` (default `data/eval/runs/<time>/`): it copies private data, and `sanity.csv` lists catalog part names.

## Architecture

`API → BLL → DAL` (EF Core, Postgres). The engines are in `src/Struct.BLL/Core/`, with no EF or HTTP; they get parts through `IComponentRepository`, so tests run without a database.

- `TaskRecommendationEngine` (Work tasks) wraps `GameRecommendationEngine` (Gaming games), which wraps `RecommendationEngine`. Without tasks or games the request reaches the inner one unchanged.
- Solvers: `GreedySolver` (baseline), `GreedyLocalSearchSolver`, `MultiStartSolver` (the live `IBuildSolver`), `ExactBuildSolver` (reference optimum in the harness, also the solver for games).
- Profiles (fill sequence, weights, floors), scoring, tasks and the PSU formula are in `appsettings.json` (`Engine:*`), bound once at startup; an unknown key stops startup. The fill order is deliberate (CPU and GPU before PSU, so the TDP is known).
- A missing spec skips the compatibility check that needs it, on purpose (dirty data). The power check is different: an unknown TDP gets a default, and a PSU without wattage is rejected.
- Scores compare only within a category. CPU and GPU are ratios to the frozen `BenchmarkScores.References` parts, capped at 1. `PerformanceScorer.Display` (√) is for what people see and for the balance check; the objective sums the linear score.
- `Office` is not a purpose a user can pick. It is the `office` work task and stays a scoring profile.
- Games come from `games.csv` next to the PassMark tables. A missing file or an unknown model name stops startup.
- Work task minimums are the vendor's recommended ones; a task with minimums needs `Sources`.

### API answers

`README.md` ("How it works") explains `minBudget`, `conflicts` and `requiredWatts`. In addition:

- An incomplete `recommend` build is a 422 with the full result. Each of `failedSlots` has `blockedByIds`: the pinned parts that no part of that slot fits (empty when pins are not the cause). `minBudget` is null when money is not the reason.
- Pinned parts dearer than the budget give a 400 `{message, minBudget}`. Unlike in the 422, this `minBudget` does not pay for game minimums.
- `alternatives`: `conflicts[]` is `{code, slots, needs, has}`, with `needs` and `has` null when there is no number to compare (socket, board size). `requiredWatts` is null without a PSU.

## Catalog and seeding

`fetch_xkom.py` (x-kom.pl) → `data/xkom_raw/` → `xkom_to_catalog.py` → `data/catalog.xlsx` (also edited by hand) → `excel_to_catalog.py` → `data/clean_database.json` → seeder at API startup.

- A full `xkom_to_catalog.py` run overwrites the workbook (`catalog.pcpp.xlsx` is a backup made only once) and leaves `DiskMark` and `DiskMarkEstimated` empty: refill them with `data/ssd-passmark-match/apply.py`, then convert. `--append-since` keeps the workbook and appends new records.
- `--snapshot-date` is the day the prices were collected.
- The seeder keeps only rows with a real `PricePln` (no price estimation). A missing spec stays missing, never `"0"`.
- **Seeding only runs into an empty `Components` table.** It must never delete components (saved builds reference them). A new catalog reaches an existing Docker setup only after `docker compose down -v`, which also drops saved builds.
- Startup fails without usable PassMark tables, and on an empty database without a usable catalog. Paths: `Seeding:CatalogPath`, `Seeding:BenchmarksPath`; compose mounts `./data` or `STRUCT_CATALOG_DIR`.

## Conventions

- **Keep code comments minimal.** Comment only a short *why* the code can't show. No changelog/history comments ("fixed in…", "used to…"), no restating what the code does — the git diff is the record.
- **GitHub flow:** work on a branch, open a PR into `main`, merge only when CI (`.github/workflows/ci.yml` orchestrates reusable `secrets.yml`, `backend.yml`, `frontend.yml`, `scraper.yml`, `e2e.yml`; the single required check is `CI result`; `sonar.yml` (SonarQube Cloud, project `some1less_struct.io`) is informational and not part of it) is green. The user merges.
- **npm on macOS drops Linux-only optional deps (`@emnapi/*`) from `package-lock.json`**, which breaks `npm ci` in CI. After any `npm install`, regenerate the lock in Linux: `docker run --rm -v <copy-of-frontend>:/app -w /app node:24 npm install --package-lock-only`, then confirm `npm ci --dry-run` there.
- **Commits: never add Claude as co-author.** No `Co-Authored-By: Claude` trailer and no "Generated with Claude Code" lines in commit messages or PR bodies.
- **PR descriptions:** compact, English, exactly four sections, plus a `Closes #N` / `Refs #N` line when an issue exists:
  - `What` and `Why`: short bullets.
  - `How it works`: show it visually (diagram, table, before/after) and explain briefly how it is built and works. For a trivial PR, a one-line sample is enough.
  - `Verification`: concrete, meaningful checks with proof that the change works across the relevant cases (e.g. a sweep on base vs branch): exact input, observed output (raw log excerpt, numbers), before vs after, a negative control, as applicable. Unit tests are not proof; test counts go in a footnote at most.
- **Replies: ~80% ASD-STE100, ~20% softening.** Write in the style of ASD-STE100 Simplified Technical English (short sentences, one idea per sentence, active voice, simple words, no idioms), in the language the user writes in. Use about a fifth for softening: a friendly connector or a short human note.

## State

There is **no authentication yet**: passwords are placeholder strings and controllers are open. Don't assume an auth or identity context exists.
