using System.Text.Json.Serialization;

namespace ArchLens.Domain.Models;

public sealed class SolutionModel
{
    public string Name { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public List<ProjectModel> Projects { get; set; } = [];
    public List<DependencyEdge> Dependencies { get; set; } = [];
    public List<FlowChain> FlowChains { get; set; } = [];
    public MetricsModel Metrics { get; set; } = new();
    public List<ArchitecturalIssue> Issues { get; set; } = [];
    public DateTime AnalyzedAt { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public Dictionary<string, TypeModel> TypeLookup { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
