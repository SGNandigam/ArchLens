namespace ArchLens.Domain.Models;

public sealed class MetricsModel
{
    public int TotalProjects { get; set; }
    public int TotalNamespaces { get; set; }
    public int TotalTypes { get; set; }
    public int TotalMethods { get; set; }
    public int TotalInterfaces { get; set; }
    public int TotalClasses { get; set; }
    public int CircularDependencyCount { get; set; }
    public int LayerViolationCount { get; set; }
    public int GodClassCount { get; set; }
    public int HighCouplingCount { get; set; }
    public int UnusedServiceCount { get; set; }
    public int FlowChainCount { get; set; }
    public double MaxFanIn { get; set; }
    public double MaxFanOut { get; set; }
    public double AverageFanIn { get; set; }
    public double AverageFanOut { get; set; }
    public List<TypeMetrics> TypeMetrics { get; set; } = [];
}
