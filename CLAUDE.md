# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

Struct is a PJATK engineering-thesis project: an ASP.NET Core (.NET 9) Web API that recommends complete, compatible PC builds for a given budget and purpose. The **recommendation engine is the agreed core feature** — algorithm quality and its defensibility matter more than breadth of features. The component catalog is a hand-curated `data/catalog.xlsx` (local only, not in git), converted to JSON by `scraper/excel_to_catalog.py`; a C# seeder loads it into Postgres. CPU and GPU scores come from PassMark tables in `data/benchmarks/`, and SSD speed from PassMark Disk Mark values in the catalog (all local only, never commit them).

## Commands

```bash
# Build / test (run from repo root)
dotnet build Struct.sln
dotnet test tests/Struct.Tests/Struct.Tests.csproj
dotnet test --filter "FullyQualifiedName~RecommendationEngineTests"   # one class
dotnet test --filter "FullyQualifiedName~UpgradePass_SpendsLeftoverBudget_ToUpgradeTheGpu"   # one test (xUnit has no Name= filter)

# Run the API locally (expects Postgres reachable; the connection string with password lives in user-secrets)
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=struct_db;Username=postgres;Password=<pw>" --project src/Struct.API
dotnet run --project src/Struct.API           # Swagger UI at /swagger in Development

# Full stack via Docker (API + Postgres, reads .env for POSTGRES_*)
docker compose up --build

# Frontend (from frontend/): lint, unit tests (vitest), E2E (Playwright; needs the API up via docker compose)
npm run lint && npm test
npm run test:e2e

# Catalog: xlsx -> seed JSON, and its tests (from scraper/; requirements.txt is uv-locked with hashes from requirements.in)
python excel_to_catalog.py --snapshot-date YYYY-MM-DD      # data/catalog.xlsx -> data/clean_database.json
pytest

# PassMark tables -> data/benchmarks (from scraper/); needed to run the API and the harness
python fetch_benchmarks.py

# Evaluation harness: greedy vs greedy+LS vs multi-start vs exact grid + TopK/λ sweeps + plausibility pass → data/eval/runs/<time>/ (gitignored)
dotnet run -c Release --project tools/Struct.Evaluation [path/to/clean_database.json] [output/dir]

# HTTP smoke checks against a running API
scripts/smoke.sh [http://localhost:8080]

# EF Core migrations — migrations live in Struct.DAL, startup project is Struct.API
dotnet ef migrations add <Name> --project src/Struct.DAL --startup-project src/Struct.API
dotnet ef database update      --project src/Struct.DAL --startup-project src/Struct.API
```

The harness grids cover Gaming and Work; `tasks.csv` has every work task at its `minBudget` and then on the multiples of 500 up to 25000 zł, plus the grid's plain Work rows at those multiples as `work`. The plausibility pass runs the live solver and exact on budgets 3000-25000. It writes `sanity.csv` next to `grid.csv`, one row per finding (`violation`, `exempt` or `report`). The rules and all thresholds live in `tools/Struct.Evaluation/Plausibility.cs`. Every run gets its own folder, by default `data/eval/runs/<local time>/`; the optional second argument sets another one, which must be empty (a run never overwrites another). The folder also keeps `run.json` (commit, dirty flag, sha256 of the catalog and of both PassMark tables, duration), copies of the catalog, both PassMark tables and `appsettings.json`, and `changes.patch` when the tree is dirty. Each finished run appends its headline numbers to `data/eval/history.csv`. Keep output under `data/` (gitignored): `sanity.csv` lists catalog part names.

Note the Postgres port mismatch: `appsettings.json` points at `localhost:5432`, but `compose.yaml` publishes the DB container on host port **5322**. Running the API on the host against the Dockerized DB requires overriding the connection string's port.

## Architecture

Classic 3-layer split, each a separate project referenced one direction only (`API → BLL → DAL`):

- **`src/Struct.API`** — controllers, `Program.cs` (DI registration + startup seeding), and the seeding pipeline. `AlgorithmsController` exposes the three algorithm endpoints: `POST /api/algorithms/recommend`, `POST /api/algorithms/validate-build` and `POST /api/algorithms/alternatives` (`BuildAlternatives`: for every slot of a given build, each part with whether it fits the rest, its score and the new total, plus `nearestIds`, up to two cheaper and two dearer steps among the parts the recommender itself could pick). The other controllers are standard CRUD over the entities.
- **`src/Struct.BLL`** — business logic. Two distinct halves:
  - `Services/` — CRUD services behind interfaces, mapping entities ↔ DTOs with **Mapster** (`.Adapt<T>()`, convention-based, no central config).
  - `Core/` — **the engines, and the heart of the thesis.** All three are pure classes behind interfaces (`ICompatibilityEngine`, `IPerformanceScorer`, `IRecommendationEngine`) with zero infrastructure dependencies — which is why they are unit-testable without a database.
- **`src/Struct.DAL`** — EF Core (`AppDbContext`), entity models, repositories, and migrations. Postgres via Npgsql; `Component.TechnicalSpecs` is a `Dictionary<string,string>` stored as `jsonb`.

### How the engines fit together

`RecommendationEngine.GenerateRecommendationAsync` loads candidates for every slot of the purpose's profile, hands them to an `IBuildSolver` as a `BuildProblem`, and shapes the `BuildSolution` into the API result. Four solvers, all in DI: `GreedySolver` (baseline), `GreedyLocalSearchSolver` (greedy + completion/repair + upgrade pass), `MultiStartSolver` (greedy+LS once unrestricted and once per platform = board socket + RamType, keeps the best by (filled, objective); a profile's `AltStartUncappedSlots` (Gaming: GPU) repeats all those starts with no slot cap on those slots; the one the live API uses via `IBuildSolver`), `ExactBuildSolver` (branch-and-bound over top-K, the reference optimum for evaluation). The greedy path:

1. A **weight matrix** and a **fill sequence** per scoring purpose (`Gaming` / `Work` / `Office`; a user picks Gaming or Work) come from `appsettings.json` (`Engine:Recommendation:Profiles`), as do the slot tolerance, min budget, objective λ/θ, solver TopK and PSU formula. Settings are plain records bound once at startup (`ErrorOnUnknownConfiguration`); tests bind the same file via `TestConfig`. The sequence is deliberately ordered (e.g. GPU-first for Gaming) so that by the time the PSU slot is filled, CPU+GPU TDP is known, and by the case slot, GPU length is known.
2. For each category slot it filters candidates by an allocated **slot budget** (with `SlotBudgetTolerance`, capped by remaining global budget), filters by `CompatibilityEngine.CheckCompatibility` against the partial `BuildContext`, ranks survivors by `PerformanceScorer.CalculateScore`, and picks the best.
3. **Budget redistribution**: leftover (or overspend) from a slot cascades proportionally onto the remaining slots' budgets by their weights.

- `CompatibilityEngine` is **side-effect-free**: it clones the `BuildContext`, assigns the candidate, and runs socket / RAM / power / physical-clearance rules. A **missing spec means the check is skipped (silent pass)** — intentional, for dirty scraped data. Rules read string specs out of `TechnicalSpecs`.
- `PerformanceScorer` hands each part to its category scorer (`CategoryScorers.cs`): CPU and GPU are PassMark ratios, the others come from specs with parameters in `Engine:Scoring`, and the PSU scores 0. An SSD mixes capacity with its `DiskMark` spec (log-scaled between `HddDiskMark` and `ReferenceDiskMark`). Speed above `EnoughDiskMark` and capacity above `EnoughGb` (HDDs too) add nothing. A missing mark, like an HDD, has speed 0. `Display` (√) is only for the UI and the bottleneck check. Scores are comparable only *within* a category, not across.

### Games

With `games` in the request (Gaming only), `GameRecommendationEngine` (`Core/Recommendation/Games/`) wraps `RecommendationEngine`: it hides parts below the games' minimum requirements, moves weight between CPU and GPU by `gpu_gain`, solves with the exact solver (`Engine:Games`) and shows that build only when it is better than today's. Without games today's engine answers. The games come from `games.csv` next to the PassMark tables (invented rows in `tests/fixtures/benchmarks/`); startup fails without it and computes each game's `minBudget`.

### Work tasks

With `tasks` in the request (Work only), `TaskRecommendationEngine` (`Core/Recommendation/Tasks/`) wraps the games engine: `TaskProfile.Compose` turns the picked tasks (`Engine:Tasks`: GPU weight, the vendor's recommended minimums and their sources) into a profile, and the live solver builds with it. When no task needs a card, the GPU slot goes and only CPUs with their own graphics (read from the model name) are candidates. Without tasks nothing changes. `Office` is not a purpose a user can ask for: it is the `office` task, and stays a scoring profile.

### Component catalog flow

The catalog comes from x-kom.pl: `scraper/fetch_xkom.py` crawls it into `data/xkom_raw/*.jsonl`, and `scraper/xkom_to_catalog.py` maps that onto `data/catalog.xlsx` (one sheet per category, PLN prices; the previous workbook is kept once as `data/catalog.pcpp.xlsx`), which can still be edited by hand. The `Ssd` sheet also has `DiskMark` (PassMark Disk Mark, the median per drive line and capacity) and `DiskMarkEstimated` (set when there is no reliable match for that line and capacity and the value is the median of the same interface class); a full rebuild by `xkom_to_catalog.py` leaves both empty (refill them with `data/ssd-passmark-match/apply.py`, then run the converter), and the seeder warns about each SSD without a mark. **`data/` is gitignored on purpose: the repo is public and the dataset is the author's own work — never commit it or anything generated from it.** `scraper/excel_to_catalog.py` validates it and writes `data/clean_database.json` (`--snapshot-date` = the day prices were collected). The old PCPartPicker/Apify scrapers sit in `scraper/legacy/` for provenance only. At API startup, `Program.cs` runs `DatabaseSeeder.SeedFromDirectoryAsync` against `Seeding:CatalogPath` (default `data/clean_database.json`; `docker compose` mounts `./data`, CI mounts `tests/fixtures/`, a small synthetic catalog with invented prices). The seeder dispatches each row to a per-category `IComponentParser` (`Parsers/`) that copies the present `TechnicalSpecs` keys the engines read (a missing spec stays missing, never `"0"`), and keeps only rows with a real `PricePln` (no price estimation). **Seeding only runs into an empty `Components` table** — it must never delete existing components (saved builds reference them). So a new catalog reaches an existing Docker setup only after the DB volume is recreated (`docker compose down -v`, which also drops saved builds). Startup fails loudly when the catalog file is missing or yields no usable rows.

**PassMark tables** (`CPU_benchmark_v4.csv`, `GPU_benchmarks_v7.csv`) are not in git: PassMark's terms do not allow publishing them without permission. `scraper/fetch_benchmarks.py` writes them to `data/benchmarks/`; the API reads them from `Seeding:BenchmarksPath` (default `../../data/benchmarks`), the harness always reads `data/benchmarks/`, and both fail at startup when a file is missing or has no usable rows. `docker compose` reads `benchmarks/` inside the mounted catalog folder, so CI gets the invented marks in `tests/fixtures/benchmarks/`. The same holds for the Disk Mark values: no real mark goes into code, tests, fixtures, config or commit messages.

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

## Active refactoring context

This codebase is mid-refactor following a code review. **Read `~/Desktop/main/Claude/Claude+Obsidian/Struct/Refactoring/Refactoring Plan — Phases.md`** (Obsidian vault) before non-trivial work — it has the phase plan and rationale; the `Feedbacks/` folder beside it has the detailed findings.

- `tests/Struct.Tests` is a **characterization suite**: it pins *current* behavior, including known bugs. Tests named `_KnownBug` / `_KnownGap` assert today's incorrect behavior on purpose. When you fix one of those bugs, the corresponding test is **expected to fail** — update it as part of the fix; that diff is the record of what changed. Run `dotnet test` to confirm the baseline is green before changing engine code.
- Known issues actively being addressed (don't "discover" them as new): partial builds drop failed slots and report `ActualTotalPrice = 0`; displayed score can exceed 1.0; greedy allocation strands budget; cooler-height/RAM-slot compatibility unchecked.
- There is **no authentication yet** — passwords are placeholder strings and controllers are open. Don't assume an auth/identity context exists.
