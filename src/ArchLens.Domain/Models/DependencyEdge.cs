using ArchLens.Domain.Enums;

namespace ArchLens.Domain.Models;

public sealed class DependencyEdge
{
    public string Source { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public DependencyType Type { get; set; }
    public int Weight { get; set; } = 1;
    public string? Metadata { get; set; }
}
