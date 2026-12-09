using Struct.Evaluation;

// Run from the repo root: dotnet run -c Release --project tools/Struct.Evaluation [catalog.json] [output dir, default data/eval]
var harness = EvaluationSetup.FromRepo(Directory.GetCurrentDirectory(), args.FirstOrDefault() ?? EvaluationSetup.DefaultCatalog);
harness.WriteAll(args.Length > 1 ? args[1] : Path.Combine("data", "eval"));
