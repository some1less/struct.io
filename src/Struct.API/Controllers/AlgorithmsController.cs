using Mapster;
using Microsoft.AspNetCore.Mvc;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;
using Struct.BLL.Services.Interfaces;

namespace Struct.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AlgorithmsController : ControllerBase
{
    private const decimal MaxBudget = 1_000_000m;

    private readonly IRecommendationEngine _recommendationEngine;
    private readonly ICompatibilityEngine _compatibilityEngine;
    private readonly IComponentService _componentService;
    private readonly RecommendationSettings _settings;
    private readonly GameBudgets _games;
    private readonly TaskBudgets _tasks;
    private readonly BuildAlternatives _alternatives;

    public AlgorithmsController(
        IRecommendationEngine recommendationEngine,
        ICompatibilityEngine compatibilityEngine,
        IComponentService componentService,
        RecommendationSettings settings,
        GameBudgets games,
        TaskBudgets tasks,
        BuildAlternatives alternatives)
    {
        _alternatives = alternatives;
        _games = games;
        _tasks = tasks;
        _recommendationEngine = recommendationEngine;
        _compatibilityEngine = compatibilityEngine;
        _componentService = componentService;
        _settings = settings;
    }

    [HttpPost("recommend")]
    public async Task<IActionResult> Recommend([FromBody] RecommendationRequest request)
    {
        if (request.Budget < _settings.MinBudget)
        {
            return BadRequest(
                new { Message = $"Budget is too low. Minimum budget for a valid PC build is {Money.Zl(_settings.MinBudget)}." });
        }

        if (request.Budget > MaxBudget)
        {
            return BadRequest(new { Message = $"Budget is too high. Maximum budget is {Money.Zl(MaxBudget)}." });
        }

        if ((GamesError(request.Purpose, request.Games, request.Budget) ?? TasksError(request.Purpose, request.Tasks, request.Budget)) is { } error)
        {
            return BadRequest(new { Message = error });
        }

        RecommendationResult result;
        try
        {
            result = await _recommendationEngine.GenerateRecommendationAsync(request);
        }
        catch (InvalidPinnedPartsException ex)
        {
            return BadRequest(new { ex.Message, ex.MinBudget });
        }

        if (!result.IsSuccess)
        {
            return UnprocessableEntity(result);
        }

        return Ok(result);
    }

    [HttpPost("alternatives")]
    public async Task<IActionResult> Alternatives([FromBody] AlternativesRequest request)
    {
        if (request.ComponentIds.Length == 0)
        {
            return BadRequest(new { Message = "Component ID list cannot be empty." });
        }

        if ((GamesError(request.Purpose, request.Games, null) ?? TasksError(request.Purpose, request.Tasks, null)) is { } error)
        {
            return BadRequest(new { Message = error });
        }

        try
        {
            return Ok(await _alternatives.ForAsync(request));
        }
        catch (InvalidPinnedPartsException ex)
        {
            return BadRequest(new { ex.Message });
        }
    }

    private string? GamesError(Purpose purpose, string[] games, decimal? budget)
    {
        if (games.Length == 0) return null;
        if (purpose != Purpose.Gaming) return "Games can be picked only for the Gaming purpose.";

        return PickError("game", games, _games.Games.Select(g => (g.Id, g.Name, g.MinBudget)), budget);
    }

    private string? TasksError(Purpose purpose, string[] tasks, decimal? budget)
    {
        if (tasks.Length == 0) return null;
        if (purpose != Purpose.Work) return "Tasks can be picked only for the Work purpose.";
        return PickError("task", tasks, _tasks.Tasks.Select(t => (t.Id, t.Name, t.MinBudget)), budget);
    }

    /// <param name="budget">Null when the request has none: then only unknown ids are errors.</param>
    private static string? PickError(string kind, string[] picked, IEnumerable<(string Id, string Name, decimal MinBudget)> offered,
        decimal? budget)
    {
        var byId = offered.ToDictionary(o => o.Id);
        foreach (var id in picked)
        {
            if (id == null || !byId.TryGetValue(id, out var pick)) return $"Unknown {kind} '{id}'.";
            if (budget < pick.MinBudget) return $"{pick.Name} needs a budget of at least {Money.Zl(pick.MinBudget)}.";
        }

        return null;
    }

    [HttpPost("validate-build")]
    public async Task<IActionResult> ValidateBuild([FromBody] List<int> componentIds)
    {
        if (componentIds == null || !componentIds.Any())
        {
            return BadRequest(new { Message = "Component ID list cannot be empty." });
        }

        var buildContext = new BuildContext();

        foreach (var id in componentIds)
        {
       
            var componentDto = await _componentService.GetByIdAsync(id);
            if (componentDto == null)
            {
                return NotFound(new { Message = $"Component with ID {id} not found." });
            }

            var component = componentDto.Adapt<DAL.Models.Component>();

            buildContext.Assign(component);
        }

        var distinctViolations = buildContext.Components
            .SelectMany(c => _compatibilityEngine.CheckCompatibility(buildContext, c).Violations)
            .Distinct()
            .ToList();

        return Ok(new
        {
            IsCompatible = !distinctViolations.Any(),
            Violations = distinctViolations
        });
    }
}
