using Struct.BLL.Core.Recommendation;
using Struct.BLL.Core.Recommendation.Models;

namespace Struct.Tests.TestSupport;

public sealed class RecordingSolver : IBuildSolver
{
    public List<BuildProblem> Calls { get; } = [];

    public BuildSolution Solve(BuildProblem problem)
    {
        Calls.Add(problem);
        return new BuildSolution();
    }
}
