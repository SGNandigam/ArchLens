using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Detectors;

/// <summary>
/// Detects circular dependencies using DFS-based cycle detection.
/// Operates on both project-level and type-level dependency graphs.
/// Time complexity: O(V + E) where V = nodes, E = edges.
/// </summary>
public sealed class CircularDependencyDetector : IArchitecturalDetector
{
    private readonly ILogger<CircularDependencyDetector> _logger;

    public CircularDependencyDetector(ILogger<CircularDependencyDetector> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public string DetectorName => "CircularDependencyDetector";

    public List<ArchitecturalIssue> Detect(SolutionModel solution)
    {
        var issues = new List<ArchitecturalIssue>();

        // Detect project-level circular dependencies
        var projectGraph = BuildAdjacencyList(
            solution.Projects.Select(p => p.Name),
            solution.Projects.SelectMany(p =>
                p.ProjectReferences.Select(r => (Source: p.Name, Target: r))));

        var projectCycles = FindCycles(projectGraph);
        foreach (var cycle in projectCycles)
        {
            issues.Add(new ArchitecturalIssue
            {
                Type = IssueType.CircularDependency,
                Severity = IssueSeverity.Error,
                Description = $"Circular project dependency detected: {string.Join(" → ", cycle)} → {cycle[0]}",
                AffectedNodes = cycle,
                Suggestion = "Extract shared interfaces into a separate project to break the cycle."
            });
        }

        // Detect type-level circular dependencies
        var typeDeps = solution.Dependencies
            .Where(d => d.Type is DependencyType.Inheritance
                     or DependencyType.InterfaceImplementation
                     or DependencyType.ConstructorInjection
                     or DependencyType.FieldDependency)
            .ToList();

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .Select(t => t.FullName);

        var typeGraph = BuildAdjacencyList(
            allTypes,
            typeDeps.Select(d => (d.Source, d.Target)));

        var typeCycles = FindCycles(typeGraph);
        foreach (var cycle in typeCycles)
        {
            issues.Add(new ArchitecturalIssue
            {
                Type = IssueType.CircularDependency,
                Severity = IssueSeverity.Warning,
                Description = $"Circular type dependency: {string.Join(" → ", cycle)} → {cycle[0]}",
                AffectedNodes = cycle,
                Suggestion = "Introduce an interface or mediator pattern to break the cycle."
            });
        }

        _logger.LogDebug("CircularDependencyDetector found {Count} issues", issues.Count);
        return issues;
    }

    public static Dictionary<string, HashSet<string>> BuildAdjacencyList(
        IEnumerable<string> nodes,
        IEnumerable<(string Source, string Target)> edges)
    {
        var graph = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var node in nodes)
        {
            if (!graph.ContainsKey(node))
                graph[node] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var (source, target) in edges)
        {
            if (!graph.ContainsKey(source))
                graph[source] = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            graph[source].Add(target);
        }

        return graph;
    }

    public static List<List<string>> FindCycles(Dictionary<string, HashSet<string>> graph)
    {
        var cycles = new List<List<string>>();
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var inStack = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var stack = new List<string>();

        foreach (var node in graph.Keys)
        {
            if (!visited.Contains(node))
            {
                DFS(node, graph, visited, inStack, stack, cycles);
            }
        }

        return cycles;
    }

    private static void DFS(
        string node,
        Dictionary<string, HashSet<string>> graph,
        HashSet<string> visited,
        HashSet<string> inStack,
        List<string> stack,
        List<List<string>> cycles)
    {
        visited.Add(node);
        inStack.Add(node);
        stack.Add(node);

        if (graph.TryGetValue(node, out var neighbors))
        {
            foreach (var neighbor in neighbors)
            {
                if (!visited.Contains(neighbor))
                {
                    DFS(neighbor, graph, visited, inStack, stack, cycles);
                }
                else if (inStack.Contains(neighbor))
                {
                    // Found a cycle — extract it
                    var cycleStart = stack.IndexOf(neighbor);
                    if (cycleStart >= 0)
                    {
                        var cycle = stack.GetRange(cycleStart, stack.Count - cycleStart);
                        // Only add unique cycles (check by sorted content)
                        if (!cycles.Any(c => c.Count == cycle.Count &&
                            new HashSet<string>(c, StringComparer.OrdinalIgnoreCase)
                                .SetEquals(cycle)))
                        {
                            cycles.Add(new List<string>(cycle));
                        }
                    }
                }
            }
        }

        stack.RemoveAt(stack.Count - 1);
        inStack.Remove(node);
    }
}
