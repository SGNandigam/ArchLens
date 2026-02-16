using ArchLens.Application.Interfaces;
using ArchLens.Domain.Enums;
using ArchLens.Domain.Models;
using Microsoft.Extensions.Logging;

namespace ArchLens.Infrastructure.Builders;

/// <summary>
/// Builds a comprehensive dependency graph from the analyzed solution model.
/// Extracts edges from:
/// - Project references
/// - Base type inheritance
/// - Interface implementations
/// - Constructor injection (DI)
/// - Field dependencies
/// - Method invocations
/// </summary>
public sealed class DependencyGraphBuilder : IDependencyGraphBuilder
{
    private readonly ILogger<DependencyGraphBuilder> _logger;

    public DependencyGraphBuilder(ILogger<DependencyGraphBuilder> logger)
    {
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public List<DependencyEdge> BuildDependencyGraph(SolutionModel solution)
    {
        var edges = new List<DependencyEdge>();
        var edgeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1. Project-level references
        foreach (var project in solution.Projects)
        {
            foreach (var refName in project.ProjectReferences)
            {
                AddEdge(edges, edgeSet, project.Name, refName,
                    DependencyType.ProjectReference, "Project reference");
            }
        }

        var allTypes = solution.Projects
            .SelectMany(p => p.Namespaces)
            .SelectMany(n => n.Types)
            .ToList();

        var typeFullNames = allTypes
            .Select(t => t.FullName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var type in allTypes)
        {
            // 2. Inheritance
            if (!string.IsNullOrEmpty(type.BaseType) &&
                typeFullNames.Contains(type.BaseType) &&
                type.BaseType != "object" &&
                type.BaseType != "System.Object")
            {
                AddEdge(edges, edgeSet, type.FullName, type.BaseType,
                    DependencyType.Inheritance, "Base type");
            }

            // 3. Interface implementation
            foreach (var iface in type.ImplementedInterfaces)
            {
                if (typeFullNames.Contains(iface))
                {
                    AddEdge(edges, edgeSet, type.FullName, iface,
                        DependencyType.InterfaceImplementation, "Implements interface");
                }
            }

            // 4. Constructor injection
            foreach (var param in type.ConstructorParameters)
            {
                if (typeFullNames.Contains(param.Type))
                {
                    AddEdge(edges, edgeSet, type.FullName, param.Type,
                        DependencyType.ConstructorInjection, $"Constructor param: {param.Name}");
                }
            }

            // 5. Field dependencies
            foreach (var field in type.Fields)
            {
                if (typeFullNames.Contains(field.Type))
                {
                    AddEdge(edges, edgeSet, type.FullName, field.Type,
                        DependencyType.FieldDependency, $"Field: {field.Name}");
                }
            }

            // 6. Property dependencies
            foreach (var prop in type.Properties)
            {
                if (typeFullNames.Contains(prop.Type))
                {
                    AddEdge(edges, edgeSet, type.FullName, prop.Type,
                        DependencyType.PropertyDependency, $"Property: {prop.Name}");
                }
            }

            // 7. Method invocations
            foreach (var method in type.Methods)
            {
                foreach (var invocation in method.Invocations)
                {
                    // Extract the containing type from "Namespace.Type.Method" pattern
                    var lastDot = invocation.LastIndexOf('.');
                    if (lastDot <= 0) continue;

                    var targetType = invocation[..lastDot];
                    if (typeFullNames.Contains(targetType) &&
                        !targetType.Equals(type.FullName, StringComparison.OrdinalIgnoreCase))
                    {
                        AddEdge(edges, edgeSet, type.FullName, targetType,
                            DependencyType.MethodInvocation, $"Calls: {invocation}");
                    }
                }
            }
        }

        _logger.LogDebug("Built dependency graph with {EdgeCount} edges", edges.Count);
        return edges;
    }

    private static void AddEdge(
        List<DependencyEdge> edges,
        HashSet<string> edgeSet,
        string source, string target,
        DependencyType type, string? metadata)
    {
        var key = $"{source}|{target}|{type}";
        if (edgeSet.Add(key))
        {
            edges.Add(new DependencyEdge
            {
                Source = source,
                Target = target,
                Type = type,
                Weight = 1,
                Metadata = metadata
            });
        }
    }
}
