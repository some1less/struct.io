namespace Struct.BLL.Core.Compatibility;

public class CompatibilityResult
{
    public bool IsCompatible => Conflicts.Count == 0;
    public List<Violation> Conflicts { get; } = new();
    public IEnumerable<string> Violations => Conflicts.Select(c => c.Text);
}