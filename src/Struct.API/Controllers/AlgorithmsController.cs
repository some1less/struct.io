using Mapster;
using Microsoft.AspNetCore.Mvc;
using Struct.BLL.Core;
using Struct.BLL.Core.Compatibility;
using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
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
    private readonly GameBudgets? _games;

    public AlgorithmsController(
        IRecommendationEngine recommendationEngine,
        ICompatibilityEngine compatibilityEngine,
        IComponentService componentService,
        RecommendationSettings settings,
        GameBudgets? games = null)
    {
        _games = games;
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

        if (GamesError(request) is { } error)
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
            return BadRequest(new { ex.Message });
        }

        if (!result.IsSuccess)
        {
            return UnprocessableEntity(result);
        }

        return Ok(result);
    }

    private string? GamesError(RecommendationRequest request)
    {
        if (request.Games.Length == 0) return null;
        if (request.Purpose != Purpose.Gaming) return "Games can be picked only for the Gaming purpose.";

        foreach (var id in request.Games)
        {
            var game = _games?.Games.FirstOrDefault(g => g.Id == id);
            if (game == null) return $"Unknown game '{id}'.";
            if (request.Budget < game.MinBudget) return $"{game.Name} needs a budget of at least {Money.Zl(game.MinBudget)}.";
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
