using Microsoft.AspNetCore.Mvc;
using Struct.BLL.Core;
using Struct.BLL.Core.Recommendation.Games;
using Struct.BLL.Core.Recommendation.Models;
using Struct.BLL.Core.Recommendation.Tasks;

namespace Struct.API.Controllers;

[ApiController]
[Route("api/config")]
public class ConfigController : ControllerBase
{
    private readonly RecommendationSettings _recommendation;
    private readonly ObjectiveSettings _objective;

    private readonly GameBudgets _games;
    private readonly TaskBudgets _tasks;

    public ConfigController(RecommendationSettings recommendation, ObjectiveSettings objective, GameBudgets games, TaskBudgets tasks)
    {
        _games = games;
        _tasks = tasks;
        _recommendation = recommendation;
        _objective = objective;
    }

    [HttpGet]
    public IActionResult Get() => Ok(new
    {
        _recommendation.MinBudget,
        Purposes = Purposes.Offered,
        _objective.BottleneckThreshold,
        BottleneckPurposes = _objective.BottleneckPurposes ?? Purposes.Offered,
        _games.Games,
        _tasks.Tasks
    });
}
