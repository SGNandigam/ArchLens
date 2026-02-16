using ArchLens.Domain.Models;

namespace ArchLens.Application.Interfaces;

/// <summary>
/// Builds a dependency graph from the analyzed solution model.
/// </summary>
public interface IDependencyGraphBuilder
{
    List<DependencyEdge> BuildDependencyGraph(SolutionModel solution);
}
