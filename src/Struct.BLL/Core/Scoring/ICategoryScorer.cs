using Struct.DAL.Models;

namespace Struct.BLL.Core.Scoring;

/// <summary>Scores one category from one documented source. Scores are 0..1 and comparable only within the category.</summary>
public interface ICategoryScorer
{
    Category Category { get; }

    double Score(Component component, Purpose purpose);
}
