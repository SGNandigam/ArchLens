namespace ArchLens.Domain.Models;

public sealed class TypeMetrics
{
    public string TypeName { get; set; } = string.Empty;
    public string ProjectName { get; set; } = string.Empty;
    public int FanIn { get; set; }
    public int FanOut { get; set; }
    public int MethodCount { get; set; }
    public int PropertyCount { get; set; }
    public int DependencyCount { get; set; }
    public double InstabilityIndex { get; set; }
    public double AbstractnessIndex { get; set; }
}
