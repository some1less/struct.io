using Struct.Evaluation;

// Run from the repo root: dotnet run -c Release --project tools/Struct.Evaluation [catalog.json] [output dir, default data/eval/runs/<local time>]
var root = Directory.GetCurrentDirectory();
var catalog = args.FirstOrDefault() ?? EvaluationSetup.DefaultCatalog;
// Loaded first: a missing table then fails with its own message and leaves no run folder.
var harness = EvaluationSetup.FromRepo(root, catalog);
var run = RunArchive.Start(root, catalog, args.Length > 1 ? args[1] : null, args);
var (grid, sanity) = harness.WriteAll(run.Dir);
run.Finish(grid, sanity);
