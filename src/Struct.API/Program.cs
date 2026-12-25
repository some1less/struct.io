using Microsoft.EntityFrameworkCore;
using Npgsql;
using Struct.API.Extensions.Seeding;
using Struct.API.Extensions.Seeding.Parsers;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.BLL.Core.Scoring;
using Struct.BLL.Core.Scoring.Benchmarks;
using Struct.BLL.Services.Implementations;
using Struct.BLL.Services.Interfaces;
using Struct.DAL.Context;
using Struct.DAL.Repositories.Implementations;
using Struct.DAL.Repositories.Interfaces;

var builder = WebApplication.CreateBuilder(args);


builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// The Vite frontend calls the API directly from the same machine, on whatever port it got.
builder.Services.AddCors(options =>
    options.AddPolicy("frontend", policy =>
        policy.SetIsOriginAllowed(origin => Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback)
            .AllowAnyHeader().AllowAnyMethod()));

var dataSourceBuilder = new NpgsqlDataSourceBuilder(builder.Configuration.GetConnectionString("DefaultConnection"));
dataSourceBuilder.EnableDynamicJson(); // fixing error for casting Dictionary within the Postgres
var dataSource = dataSourceBuilder.Build();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(dataSource));

/* CRUD */
// DAL Registration
builder.Services.AddScoped<IAccountRepository, AccountRepository>();
builder.Services.AddScoped<IRoleRepository, RoleRepository>();
builder.Services.AddScoped<IProfileRepository, ProfileRepository>();
builder.Services.AddScoped<IPrivacyRepository, PrivacyRepository>();
builder.Services.AddScoped<IComponentRepository, ComponentRepository>();
builder.Services.AddScoped<ISavedBuildRepository, SavedBuildRepository>();
builder.Services.AddScoped<IBuildComponentRepository, BuildComponentRepository>();

// BLL Registration
builder.Services.AddScoped<IAccountService, AccountService>();
builder.Services.AddScoped<IRoleService, RoleService>();
builder.Services.AddScoped<IProfileService, ProfileService>();
builder.Services.AddScoped<IPrivacyService, PrivacyService>();
builder.Services.AddScoped<IComponentService, ComponentService>();
builder.Services.AddScoped<ISavedBuildService, SavedBuildService>();
builder.Services.AddScoped<IBuildComponentService, BuildComponentService>();

/* BLL CORE LOGIC */
T Bind<T>(string section) where T : class =>
    builder.Configuration.GetSection(section).Get<T>(o => o.ErrorOnUnknownConfiguration = true)
    ?? throw new InvalidOperationException($"Missing config section '{section}'.");

builder.Services.AddSingleton(Bind<RecommendationSettings>("Engine:Recommendation"));
builder.Services.AddSingleton(Bind<ObjectiveSettings>("Engine:Objective"));
builder.Services.AddSingleton(Bind<CompatibilitySettings>("Engine:Compatibility").Validated());
builder.Services.AddSingleton(Bind<ExactSolverSettings>("Engine:ExactSolver").Validated());
builder.Services.AddSingleton(Bind<ScoringSettings>("Engine:Scoring").Validated());
builder.Services.AddScoped<ICompatibilityEngine, CompatibilityEngine>();
builder.Services.AddSingleton<IBenchmarkProvider>(_ =>
{
    // PassMark tables may not be published, so like the catalog they stay in data/.
    return BenchmarkScores.FromDirectory(Path.Combine(builder.Environment.ContentRootPath,
        builder.Configuration["Seeding:BenchmarksPath"] ?? throw new InvalidOperationException("Missing config 'Seeding:BenchmarksPath'.")));
});
builder.Services.AddScoped<IPerformanceScorer>(sp => new CachingScorer(new PerformanceScorer(sp.GetRequiredService<IBenchmarkProvider>(), sp.GetRequiredService<ScoringSettings>())));
builder.Services.AddScoped<BuildObjective>();
builder.Services.AddScoped<GreedySolver>();
builder.Services.AddScoped<GreedyLocalSearchSolver>();
builder.Services.AddScoped(sp => new ExactBuildSolver(sp.GetRequiredService<ICompatibilityEngine>(),
    sp.GetRequiredService<BuildObjective>(), sp.GetRequiredService<IPerformanceScorer>(),
    sp.GetRequiredService<ExactSolverSettings>(), seed: sp.GetRequiredService<MultiStartSolver>()));
// A factory, not a type: MultiStartSolver takes an IBuildSolver and would resolve itself.
builder.Services.AddScoped(sp => new MultiStartSolver(
    sp.GetRequiredService<GreedyLocalSearchSolver>(), sp.GetRequiredService<BuildObjective>()));
// The live API runs greedy + local search from every platform; the evaluation harness resolves each solver by its type.
builder.Services.AddScoped<IBuildSolver>(sp => sp.GetRequiredService<MultiStartSolver>());
builder.Services.AddScoped<RecommendationEngine>();
builder.Services.AddScoped<BuildAlternatives>();
builder.Services.AddScoped<IRecommendationEngine>(sp => ActivatorUtilities.CreateInstance<TaskRecommendationEngine>(sp,
    ActivatorUtilities.CreateInstance<GameRecommendationEngine>(sp, sp.GetRequiredService<RecommendationEngine>())));
builder.Services.AddSingleton(sp => Bind<TaskSettings>("Engine:Tasks").Validated(sp.GetRequiredService<RecommendationSettings>()));
builder.Services.AddSingleton<TaskBudgets>();
builder.Services.AddSingleton(sp => Bind<GameSettings>("Engine:Games").Validated(sp.GetRequiredService<RecommendationSettings>()));
builder.Services.AddSingleton(sp => GameCatalog.FromCsv(Path.Combine(builder.Environment.ContentRootPath,
    builder.Configuration["Seeding:BenchmarksPath"]!, GameCatalog.FileName), sp.GetRequiredService<IBenchmarkProvider>()));
builder.Services.AddSingleton<GameBudgets>();


/* DATA SEEDING - ONES AND FORALL*/
builder.Services.AddTransient<IComponentParser, CpuParser>();
builder.Services.AddTransient<IComponentParser, GpuParser>();
builder.Services.AddTransient<IComponentParser, MotherboardParser>();
builder.Services.AddTransient<IComponentParser, RamParser>();
builder.Services.AddTransient<IComponentParser, PsuParser>();
builder.Services.AddTransient<IComponentParser, CaseParser>();
builder.Services.AddTransient<IComponentParser, StorageParser>();
builder.Services.AddTransient<IComponentParser, CoolerParser>();

builder.Services.AddTransient<DatabaseSeeder>();

var app = builder.Build();

/* ACTUAL DATABASE SEEDING */
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    await services.GetRequiredService<AppDbContext>().Database.MigrateAsync();

    // The catalog is the author's own dataset and stays out of git (data/); Docker mounts it, CI mounts a fixture.
    string pathToCleanDb = Path.Combine(app.Environment.ContentRootPath,
        app.Configuration["Seeding:CatalogPath"] ?? throw new InvalidOperationException("Missing config 'Seeding:CatalogPath'."));

    await services.GetRequiredService<DatabaseSeeder>()
        .SeedFromDirectoryAsync(pathToCleanDb, services.GetRequiredService<IBenchmarkProvider>());

    services.GetRequiredService<GameSettings>();
    var clock = System.Diagnostics.Stopwatch.StartNew();
    var budgets = services.GetRequiredService<GameBudgets>();
    var leftOut = await budgets.ComputeAsync(services.GetRequiredService<GameCatalog>(), services.GetRequiredService<IComponentRepository>(),
        services.GetRequiredService<ICompatibilityEngine>(), services.GetRequiredService<IBenchmarkProvider>(),
        services.GetRequiredService<RecommendationSettings>());
    app.Logger.LogInformation("Minimum budgets of {Count} games computed in {Ms} ms.", budgets.Games.Count, clock.ElapsedMilliseconds);
    if (leftOut.Count > 0)
        app.Logger.LogWarning("No build meets the minimum requirements of these games, so they are not offered: {Games}.", string.Join(", ", leftOut));

    var tasksLeftOut = await services.GetRequiredService<TaskBudgets>().ComputeAsync(services.GetRequiredService<TaskSettings>(),
        services.GetRequiredService<IComponentRepository>(), services.GetRequiredService<ICompatibilityEngine>(),
        services.GetRequiredService<IBenchmarkProvider>(), services.GetRequiredService<RecommendationSettings>());
    if (tasksLeftOut.Count > 0)
        app.Logger.LogWarning("No build meets the minimum requirements of these tasks, so they are not offered: {Tasks}.", string.Join(", ", tasksLeftOut));
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("frontend");

app.UseAuthorization();

app.MapControllers();

app.Run();